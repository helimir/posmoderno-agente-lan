using Microsoft.Extensions.Logging;
using PosModerno.Agent.Configuration;

namespace PosModerno.Agent.Logging;

/// <summary>
/// El AVISO de arranque.
///
/// REGLA que fija esta clase: *si el canal va en claro, el agente lo dice EN
/// VOZ ALTA en el log de arranque*.
///
/// El aviso dice tres cosas, y las tres hacen falta:
///
///  1. que va EN CLARO (sin TLS),
///  2. POR QUE se permite (el loopback: el trafico no sale de la maquina),
///  3. A QUIEN va (el host del servidor).
///
/// Y EL QUE LEE EL LOG TIENE QUE PODER SABER QUE SERVIDOR ESTA EN CLARO: un
/// aviso sin destinatario no dice nada.
///
/// Y CUANDO NO HAY EXCEPCION, NO HAY AVISO: con `https://` el arranque es
/// silencioso, porque no hay nada que avisar.
/// </summary>
public sealed class StartupNotifier
{
    private readonly ILogger<StartupNotifier> _logger;

    /// <summary>
    /// Crea el notificador del arranque.
    /// </summary>
    public StartupNotifier(ILogger<StartupNotifier> logger) =>
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <summary>
    /// El aviso de arranque, si el canal va en claro.
    /// </summary>
    /// <param name="options">La configuracion del agente.</param>
    /// <param name="environmentName">El entorno del proceso.</param>
    public void Report(AgentOptions options, string? environmentName)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!ServerEndpointPolicy.TryResolveInsecureLoopback(options.Server, environmentName, out var uri))
        {
            return;
        }

        _logger.LogWarning(
            "{Aviso}",
            ServerEndpointPolicy.InsecureLoopbackWarning(uri));
    }
}
