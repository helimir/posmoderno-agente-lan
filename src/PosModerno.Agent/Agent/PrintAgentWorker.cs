using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace PosModerno.Agent.Agent;

/// <summary>
/// El TRABAJO en segundo plano del agente.
///
/// REGLA que fija esta clase: *el servicio es un servicio*: se registra,
/// arranca solo y sobrevive a un reinicio del PC.
///
/// Y EL AGENTE PARADO SIGUE VIVO: cuando el token esta revocado, el
/// servicio no se cae en un bucle de reinicios: se queda quieto, con el
/// motivo en el log, esperando a que una persona lo resuelva.
/// </summary>
public sealed class PrintAgentWorker : BackgroundService
{
    private readonly PrintAgentRunner _runner;
    private readonly ILogger<PrintAgentWorker> _logger;

    /// <summary>
    /// Crea el trabajo en segundo plano.
    /// </summary>
    public PrintAgentWorker(PrintAgentRunner runner, ILogger<PrintAgentWorker> logger)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var outcome = await _runner.RunAsync(stoppingToken).ConfigureAwait(false);

        switch (outcome)
        {
            case AgentRunOutcome.Revoked:
                _logger.LogError(
                    "El agente se detiene: el token esta revocado. Vuelva a registrar el agente " +
                    "(el registro reemplaza la fila y entrega un token nuevo).");
                break;

            case AgentRunOutcome.Failed:
                _logger.LogError("El agente se detiene: no pudo conseguir su credencial.");
                break;

            default:
                _logger.LogInformation("El agente se detiene.");
                break;
        }
    }
}
