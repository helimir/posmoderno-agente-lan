using PosModerno.Agent.Authentication;

namespace PosModerno.Agent.Registration;

/// <summary>
/// El REGISTRO del agente.
///
/// REGLA que fija esta interfaz: *el agente se registra UNA vez*.
///
/// El registro entrega el token en claro, una sola vez. A partir de ahi, el
/// token vive cifrado en el almacen y el agente se limita a usarlo.
/// </summary>
public interface IAgentRegistrationService
{
    /// <summary>
    /// Devuelve la credencial del agente, registrandolo si hace falta.
    /// </summary>
    /// <exception cref="AgentRegistrationException">
    /// El agente no tiene token guardado y no hay secreto de registro.
    /// </exception>
    Task<AgentCredentials> EnsureRegisteredAsync(CancellationToken cancellationToken);
}
