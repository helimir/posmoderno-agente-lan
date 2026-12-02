using Microsoft.Extensions.Logging.Abstractions;
using PosModerno.Agent.Agent;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Journal;
using PosModerno.Agent.Printing;
using PosModerno.Agent.Tests.Fakes;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Agent;

/// <summary>
/// El PROCESO de un trabajo.
///
/// REGLA que fija este fichero: *el hash se verifica ANTES de escribir, y el
/// journal se consulta ANTES de escribir*.
///
/// Son las dos reglas que hacen que el agente sea fiable:
///
///  1. Si el hash de los bytes NO es el del trabajo, el payload esta
///     corrupto: no se imprime, se informa. Un ticket corrupto en el papel
///     es un ticket sin validez.
///  2. Si el trabajo ya esta en el journal, el papel ya salio: NO se
///     reimprime, se cierra el trabajo y se dice.
///
/// Y EL RESULTADO SE INFORMA CON SU HASH: el hash que se informa es el del
/// trabajo, que es la prueba de custodia.
/// </summary>
public sealed class JobProcessorTests : IDisposable
{
    private const string PayloadHash = "7a3719656476dfcbb5e54c2d153e1ca803980568183b397ad1e821091bb98226";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    private readonly FakePrintAgentApiClient _api = new();
    private readonly FakePrinterWriterResolver _writers = new();
    private readonly FakePrinterWriter _writer = new();
    private readonly JsonlJournalStore _journal;

    public JobProcessorTests()
    {
        Directory.CreateDirectory(_directory);
        _journal = new JsonlJournalStore(Path.Combine(_directory, "journal.jsonl"));
        _writers.Add("TERM-01", _writer);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el agente escribe los bytes del trabajo y avisa con su hash")]
    public async Task The_agent_writes_the_bytes_of_the_job_and_reports_its_hash()
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("TICKET YA GENERADO");
        var job = Job(payload);

        var outcome = await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.Printed, outcome);
        Assert.Equal(payload, Assert.Single(_writer.Payloads));

        var reported = Assert.Single(_api.Results);
        Assert.Equal("printed", reported.Request.Status);
        Assert.Equal(PayloadHash, reported.Request.PayloadSha256);
    }

    [Fact(DisplayName = "el hash se verifica ANTES de escribir: un payload corrupto no se imprime")]
    public async Task The_hash_is_verified_before_writing_and_a_corrupt_payload_is_not_printed()
    {
        var job = Job(System.Text.Encoding.UTF8.GetBytes("bytes que no son los del trabajo"), "un-hash-que-no-cuadra");

        var outcome = await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.Failed, outcome);
        Assert.Equal(0, _writer.WriteCount);

        var reported = Assert.Single(_api.Results);
        Assert.Equal("failed", reported.Request.Status);
        Assert.NotNull(reported.Request.Error);
    }

    [Fact(DisplayName = "el hash que se informa es el del trabajo: el servidor puede aceptar el rechazo")]
    public async Task The_reported_hash_is_the_hash_of_the_job()
    {
        var job = Job(System.Text.Encoding.UTF8.GetBytes("bytes que no son los del trabajo"), "el-hash-del-trabajo");

        await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        var reported = Assert.Single(_api.Results);

        Assert.Equal("el-hash-del-trabajo", reported.Request.PayloadSha256);
    }

    [Fact(DisplayName = "un trabajo que ya salio NO se reimprime: se cierra y se dice")]
    public async Task A_job_that_already_was_printed_is_not_printed_again()
    {
        var job = Job(System.Text.Encoding.UTF8.GetBytes("TICKET"));

        // El journal dice que el papel ya salio (el agente murio antes de
        // avisar al servidor).
        await _journal.AppendAsync(
            new JournalEntry(job.JobId, "TERM-01", PayloadHash, JournalStatus.Printed, 6, "2026-12-01T10:00:00Z", null),
            CancellationToken.None);

        var outcome = await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.AlreadyPrinted, outcome);
        Assert.Equal(0, _writer.WriteCount);

        // Pero el trabajo se CIERRA: el servidor deja de ofrecerlo.
        var reported = Assert.Single(_api.Results);
        Assert.Equal("printed", reported.Request.Status);
        Assert.Equal(PayloadHash, reported.Request.PayloadSha256);
    }

    [Fact(DisplayName = "un trabajo que ya se intento tampoco se reimprime")]
    public async Task A_job_that_was_already_attempted_is_not_printed_again()
    {
        var job = Job(System.Text.Encoding.UTF8.GetBytes("TICKET"));

        await _journal.AppendAsync(
            new JournalEntry(job.JobId, "TERM-01", PayloadHash, JournalStatus.Failed, 0, "2026-12-01T10:00:00Z", "la impresora no responde"),
            CancellationToken.None);

        var outcome = await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.AlreadyAttempted, outcome);
        Assert.Equal(0, _writer.WriteCount);

        var reported = Assert.Single(_api.Results);
        Assert.Equal("failed", reported.Request.Status);
    }

    [Fact(DisplayName = "el fallo de la impresora se informa: el agente no reescribe ni improvisa")]
    public async Task A_printer_that_fails_is_reported_and_the_bytes_are_not_rewritten()
    {
        var failing = new FakePrinterWriter(new PrintWriteException("la impresora no responde"));
        var resolver = new FakePrinterWriterResolver();
        resolver.Add("TERM-01", failing);

        var job = Job(System.Text.Encoding.UTF8.GetBytes("TICKET"));

        var processor = new JobProcessor(_journal, resolver, _api, Microsoft.Extensions.Options.Options.Create(Options()), NullLogger<JobProcessor>.Instance);
        var outcome = await processor.ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.Failed, outcome);

        var reported = Assert.Single(_api.Results);
        Assert.Equal("failed", reported.Request.Status);
        Assert.Contains("la impresora no responde", reported.Request.Error!, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "una impresora que no esta en el inventario no se imprime en otra")]
    public async Task A_printer_that_is_not_in_the_inventory_is_not_printed_on_another_one()
    {
        var job = Job(System.Text.Encoding.UTF8.GetBytes("TICKET"), PayloadHash) with { PrinterKey = "TERM-99" };

        var outcome = await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.Failed, outcome);
        Assert.Equal(0, _writer.WriteCount);

        var reported = Assert.Single(_api.Results);
        Assert.Equal("failed", reported.Request.Status);
    }

    [Fact(DisplayName = "el journal deja constancia de lo que se imprimio, con su hash")]
    public async Task The_journal_records_what_was_printed_with_its_hash()
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("TICKET");
        var job = Job(payload);

        await CreateProcessor().ProcessAsync(Credentials(), job, CancellationToken.None);

        var entry = await _journal.FindAsync(job.JobId, CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(JournalStatus.Printed, entry.Status);
        Assert.Equal(job.PayloadSha256, entry.PayloadSha256);
        Assert.Equal(payload.Length, entry.BytesWritten);
    }

    private JobProcessor CreateProcessor() =>
        new(_journal, _writers, _api, Microsoft.Extensions.Options.Options.Create(Options()), NullLogger<JobProcessor>.Instance);

    private static AgentOptions Options() => new();

    private static AgentCredentials Credentials() => new(7, "el-token", "caja-01");

    /// <summary>
    /// Un trabajo cuyo hash SI cuadra con sus bytes.
    /// </summary>
    private static PrintJobDto Job(byte[] payload) => Job(
        payload,
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant());

    private static PrintJobDto Job(byte[] payload, string hash) => new(
        11,
        3,
        "TERM-01",
        Convert.ToBase64String(payload),
        hash,
        1,
        "CP850",
        42);
}
