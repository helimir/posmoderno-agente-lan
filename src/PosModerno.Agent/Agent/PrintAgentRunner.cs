using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Agent;

/// <summary>
/// El BUCLE del agente.
///
/// REGLA que fija esta clase: *el long-poll respeta al servidor*.
///
/// El `wait` se toma del `poll_after_ms` del latido: el servidor dice cada
/// cuanto espera y el agente espera lo que el servidor dice. Un agente que
/// espera lo que le parece es un agente que martillea el servidor.
///
/// Y LA REGLA QUE MAS CUESTA: *un 401 es un token REVOCADO y el agente
/// PARA*. No reintenta en bucle, no se auto-registra y no vuelve a pedir el
/// secreto: un token revocado es una decision de una persona.
///
/// Un 5xx es OTRA cosa: el servidor esta caido, y ahi si se reintenta, con
/// espera creciente.
/// </summary>
public sealed class PrintAgentRunner
{
    /// <summary>
    /// El tope del long-poll: el mismo que el del servidor.
    /// </summary>
    public const int EsperaMaximaSegundos = 30;

    private readonly IAgentRegistrationService _registration;
    private readonly IPrintAgentApiClient _api;
    private readonly JobProcessor _processor;
    private readonly AgentOptions _options;
    private readonly ILogger<PrintAgentRunner> _logger;
    private readonly IAsyncDelay _delay;
    private readonly string _serverHost;

    /// <summary>
    /// Crea el bucle del agente.
    /// </summary>
    public PrintAgentRunner(
        IAgentRegistrationService registration,
        IPrintAgentApiClient api,
        JobProcessor processor,
        IOptions<AgentOptions> options,
        ILogger<PrintAgentRunner> logger,
        IAsyncDelay delay)
    {
        _registration = registration ?? throw new ArgumentNullException(nameof(registration));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _processor = processor ?? throw new ArgumentNullException(nameof(processor));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _delay = delay ?? throw new ArgumentNullException(nameof(delay));

        // EL HOST del servidor: los avisos lo nombran, para que el que lee
        // el log sepa de que servidor se esta hablando.
        _serverHost = Configuration.ServerEndpointPolicy.HostOf(_options.Server.BaseUrl);
    }

    /// <summary>
    /// El bucle: late, tira de los trabajos, los imprime y avisa.
    /// </summary>
    public async Task<AgentRunOutcome> RunAsync(CancellationToken cancellationToken)
    {
        var backoff = new Backoff();
        var heartbeat = BuildHeartbeatRequest();

        // La credencial se pide al principio, pero un fallo de RED al
        // registrar no es motivo para rendirse: el servidor puede estar
        // caido un instante.
        AgentCredentials? credentials = null;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                credentials ??= await _registration.EnsureRegisteredAsync(cancellationToken).ConfigureAwait(false);

                var latido = await _api.HeartbeatAsync(credentials, heartbeat, cancellationToken).ConfigureAwait(false);

                ReportHeartbeat(latido);

                var wait = WaitSeconds(latido.PollAfterMs);

                var jobs = await _api.GetJobsAsync(credentials, wait, cancellationToken).ConfigureAwait(false);

                foreach (var job in jobs.Jobs)
                {
                    await _processor.ProcessAsync(credentials, job, cancellationToken).ConfigureAwait(false);
                }

                backoff.Reset();
            }
            catch (AgentRevokedException exception)
            {
                // EL 401 ES "REVOCADO": el agente para. No reintenta, no se
                // auto-registra y no vuelve a pedir el secreto.
                _logger.LogError(
                    exception,
                    "El token del agente esta revocado (401): el agente PARA. No reintenta y no se auto-registra. {Message}",
                    exception.Message);

                return AgentRunOutcome.Revoked;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return AgentRunOutcome.Cancelled;
            }
            catch (AgentRegistrationException exception)
            {
                // NO HAY CREDENCIAL Y NO SE PUEDE CONSEGUIR: es un problema de
                // configuracion (no hay secreto de registro), y un problema
                // de configuracion no se reintenta.
                _logger.LogError(
                    exception,
                    "El agente no pudo conseguir su credencial: {Message}. No se registra solo.",
                    exception.Message);

                return AgentRunOutcome.Failed;
            }
            catch (AgentApiException exception)
            {
                // Un 5xx o un 403: el servidor no pudo servir la peticion. Se
                // reintenta con espera creciente.
                _logger.LogWarning(
                    exception,
                    "El servidor no pudo servir la peticion ({Status}): {Message}. Se reintenta.",
                    (int)exception.StatusCode,
                    exception.Message);

                await _delay.DelayAsync(backoff.Next(), cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                // EL CANAL: el agente no pudo hablar con el servidor. Se dice
                // CON EL MOTIVO y CON EL SERVIDOR, porque un "fallo
                // inesperado" no dice ni por que ni con quien. Y es el fallo
                // mas esperado de todos: el servidor caido, el cable.
                _logger.LogError(
                    exception,
                    "El agente no pudo hablar con el servidor {Server}: {Motivo}. Se reintenta.",
                    _serverHost,
                    exception.Message);

                await _delay.DelayAsync(backoff.Next(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // Lo que no sea del canal ni de la API: se reintenta con
                // espera creciente. Rendirse aqui dejaria la caja muda.
                _logger.LogError(exception, "Fallo inesperado en el bucle del agente: {Message}", exception.Message);

                await _delay.DelayAsync(backoff.Next(), cancellationToken).ConfigureAwait(false);
            }
        }

        return AgentRunOutcome.Cancelled;
    }

    /// <summary>
    /// La espera del long-poll: la del servidor.
    /// </summary>
    /// <remarks>
    /// El `poll_after_ms` del latido manda. La configuracion solo hace falta
    /// para el primer latido, antes de que el servidor haya dicho nada.
    /// </remarks>
    public static int WaitSeconds(int pollAfterMs)
    {
        if (pollAfterMs <= 0)
        {
            return 0;
        }

        var seconds = (int)Math.Ceiling(pollAfterMs / 1000.0);

        return Math.Clamp(seconds, 0, EsperaMaximaSegundos);
    }

    /// <summary>
    /// El LATIDO: el inventario que el agente PUEDE usar y lo que sabe hacer.
    ///
    /// REGLA que fija este metodo: *el latido es honesto*. Se declaran las
    /// impresoras que hay y los transportes que se saben usar: nada mas.
    /// </summary>
    private HeartbeatRequest BuildHeartbeatRequest()
    {
        var printers = _options.Printers
            .Where(printer => !string.IsNullOrWhiteSpace(printer.Key))
            .Select(printer => new PrinterDeclaration(
                printer.Key.Trim(),
                printer.Name?.Trim() ?? printer.Key.Trim(),
                string.IsNullOrWhiteSpace(printer.Profile) ? null : printer.Profile.Trim(),
                printer.CharPerLine))
            .ToList();

        var capabilities = new List<string> { "escpos" };

        foreach (var transport in _options.Printers.Select(printer => printer.Transport).Distinct())
        {
            capabilities.Add(transport == Configuration.PrinterTransport.Com ? "com" : "tcp");
        }

        return new HeartbeatRequest(printers, capabilities);
    }

    /// <summary>
    /// Lo que dice el latido: los trabajos pendientes y los avisos del
    /// servidor.
    /// </summary>
    private void ReportHeartbeat(HeartbeatResponse latido)
    {
        _logger.LogInformation(
            "Latido: {Pending} trabajo(s) pendiente(s).",
            latido.PendingJobs);

        foreach (var warning in latido.Warnings ?? [])
        {
            // El AVISO no es un rechazo: una impresora apagada no es un
            // destino descartado. Se dice y se sigue.
            _logger.LogWarning(
                "El servidor avisa del destino {TargetId}: {Reason}",
                warning.TargetId,
                warning.Reason);
        }
    }
}
