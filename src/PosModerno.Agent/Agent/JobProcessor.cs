using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Journal;
using PosModerno.Agent.Printing;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Agent;

/// <summary>
/// El PROCESO de un trabajo.
///
/// REGLA que fija esta clase: *el hash se verifica ANTES de escribir, el
/// journal se consulta ANTES de escribir, y el journal se ESCRIBE ANTES de
/// escribir*.
///
/// Son las tres reglas que hacen fiable al agente:
///
///  1. Si el hash de los bytes NO es el del trabajo, el payload esta
///     corrupto: no se imprime, se informa. Un comprobante corrupto en el
///     papel es un comprobante sin validez.
///  2. Si el trabajo ya esta en el journal, CUALQUIER que sea: ya se toco.
///     No se reimprime, se cierra el trabajo y se dice.
///  3. La linea del INTENTO se escribe ANTES de los bytes. Si se escribiera
///     despues, un proceso que muriese entre el papel y el journal dejaria
///     el trabajo sin rastro: el lease venceria, el barrido lo devolveria a
///     la cola, el agente lo volveria a recibir, no encontraria nada y
///     **imprimiria el mismo ticket otra vez**.
///
/// Y EL RESULTADO SE INFORMA CON SU HASH: el hash que se informa es el del
/// trabajo, que es la prueba de custodia ante el servidor.
///
/// Y EL ORDEN COMPLETO: journal (intento) -> papel -> journal (impreso) ->
/// servidor. El aviso al servidor va el ULTIMO: si fuera antes, un crash
/// entre el papel y el aviso dejaria el trabajo cerrado en el servidor y sin
/// rastro local.
/// </summary>
public sealed class JobProcessor
{
    private readonly IJournalStore _journal;
    private readonly IPrinterWriterResolver _writers;
    private readonly IPrintAgentApiClient _api;
    private readonly AgentOptions _options;
    private readonly ILogger<JobProcessor> _logger;

    /// <summary>
    /// Crea el procesador de trabajos.
    /// </summary>
    public JobProcessor(
        IJournalStore journal,
        IPrinterWriterResolver writers,
        IPrintAgentApiClient api,
        IOptions<AgentOptions> options,
        ILogger<JobProcessor> logger)
    {
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _writers = writers ?? throw new ArgumentNullException(nameof(writers));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Procesa un trabajo: mira el journal, verifica el hash, escribe los
    /// bytes, deja constancia y avisa al servidor.
    /// </summary>
    public async Task<JobOutcome> ProcessAsync(
        Authentication.AgentCredentials credentials,
        PrintJobDto job,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(job);

        var known = await _journal.FindAsync(job.JobId, cancellationToken).ConfigureAwait(false);

        if (known is not null)
        {
            // CUALQUIER entrada previa significa "esto ya se toco": el papel
            // salio, o se intento y fallo, o se va a imprimir. En los tres
            // casos NO se reimprime: se cierra el trabajo y se dice.
            //
            // Y EL ESTADO QUE SE INFORMA: solo `Printed` afirma que el papel
            // salio. Un `Attempted` del que no hay linea de exito significa
            // que el agente no pudo saber si el papel salio: afirmar que si
            // seria mentir, y un ticket perdido en silencio es PEOR que un
            // ticket fallido y visible. Por eso se informa `failed`: el
            // backoffice lo muestra y el operador decide.
            var printed = known.Status == JournalStatus.Printed;
            var status = printed ? "printed" : "failed";
            var error = known.Error ?? (printed
                ? null
                : "El intento anterior no se pudo confirmar: el agente se reinicio antes de terminar.");

            _logger.LogInformation(
                "El trabajo {JobId} ya esta en el journal ({Status}): no se reimprime, se cierra.",
                job.JobId,
                known.Status);

            await ReportAsync(credentials, job.JobId, status, known.PayloadSha256, error, cancellationToken)
                .ConfigureAwait(false);

            return printed ? JobOutcome.AlreadyPrinted : JobOutcome.AlreadyAttempted;
        }

        byte[] payload;

        try
        {
            payload = Convert.FromBase64String(job.PayloadB64);
        }
        catch (FormatException exception)
        {
            return await FailAsync(
                credentials,
                job,
                job.PayloadSha256,
                $"Los bytes del trabajo no son base64 valido: {exception.Message}",
                cancellationToken).ConfigureAwait(false);
        }

        // EL HASH, ANTES DE ESCRIBIR. Un payload corrupto no se imprime.
        var hash = Sha256Hex(payload);

        if (!string.Equals(hash, job.PayloadSha256, StringComparison.OrdinalIgnoreCase))
        {
            return await FailAsync(
                credentials,
                job,
                job.PayloadSha256,
                "El hash de los bytes no coincide con el del trabajo: el payload esta corrupto y no se imprime.",
                cancellationToken).ConfigureAwait(false);
        }

        IPrinterWriter writer;

        try
        {
            writer = _writers.Resolve(job.PrinterKey);
        }
        catch (PrinterNotFoundException exception)
        {
            return await FailAsync(credentials, job, job.PayloadSha256, exception.Message, cancellationToken)
                .ConfigureAwait(false);
        }

        // EL INTENTO, ANTES DEL PAPEL.
        //
        // Esta linea es la que hace que el agente NO pueda imprimir dos veces
        // el mismo ticket: si el proceso muere entre aqui y el papel, el
        // journal dice "esto ya se toco" y el trabajo no se reimprime.
        //
        // Y ES DURABLE: `AppendAsync` escribe con flush a disco, asi que la
        // linea esta en el disco (no en la memoria del proceso) antes de que
        // el escritor reciba un solo byte.
        await _journal.AppendAsync(
            new JournalEntry(
                job.JobId,
                job.PrinterKey,
                job.PayloadSha256,
                JournalStatus.Attempted,
                0,
                DateTimeOffset.UtcNow.ToString("O"),
                null),
            cancellationToken).ConfigureAwait(false);

        try
        {
            await writer.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        }
        catch (PrintWriteException exception)
        {
            return await FailAsync(credentials, job, job.PayloadSha256, exception.Message, cancellationToken)
                .ConfigureAwait(false);
        }

        // EL PAPEL SALIO: la entrada pasa a `Printed`.
        await _journal.AppendAsync(
            new JournalEntry(
                job.JobId,
                job.PrinterKey,
                job.PayloadSha256,
                JournalStatus.Printed,
                payload.Length,
                DateTimeOffset.UtcNow.ToString("O"),
                null),
            cancellationToken).ConfigureAwait(false);

        await ReportAsync(credentials, job.JobId, "printed", job.PayloadSha256, null, cancellationToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "El trabajo {JobId} se imprimio en {PrinterKey} ({Bytes} bytes).",
            job.JobId,
            job.PrinterKey,
            payload.Length);

        return JobOutcome.Printed;
    }

    /// <summary>
    /// El fallo: se deja constancia, se avisa, y no se reintenta con estos
    /// bytes.
    /// </summary>
    private async Task<JobOutcome> FailAsync(
        Authentication.AgentCredentials credentials,
        PrintJobDto job,
        string payloadSha256,
        string error,
        CancellationToken cancellationToken)
    {
        _logger.LogError("El trabajo {JobId} no se pudo imprimir: {Error}", job.JobId, error);

        await _journal.AppendAsync(
            new JournalEntry(
                job.JobId,
                job.PrinterKey,
                payloadSha256,
                JournalStatus.Failed,
                0,
                DateTimeOffset.UtcNow.ToString("O"),
                error),
            cancellationToken).ConfigureAwait(false);

        await ReportAsync(credentials, job.JobId, "failed", payloadSha256, error, cancellationToken)
            .ConfigureAwait(false);

        return JobOutcome.Failed;
    }

    /// <summary>
    /// El resultado viaja con SU HASH: el hash de los bytes que el agente
    /// dice haber escrito. Es la prueba de custodia.
    /// </summary>
    private async Task ReportAsync(
        Authentication.AgentCredentials credentials,
        int jobId,
        string status,
        string payloadSha256,
        string? error,
        CancellationToken cancellationToken)
    {
        await _api.ReportResultAsync(
            credentials,
            jobId,
            new PrintResultRequest(status, payloadSha256, error),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// El hash de los bytes, en hexadecimal en minusculas.
    /// </summary>
    private static string Sha256Hex(byte[] payload) =>
        Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
}
