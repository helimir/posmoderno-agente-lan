namespace PosModerno.Agent.Registration;

/// <summary>
/// El agente NO PUEDE hablar con el servidor.
///
/// REGLA que fija esta excepcion: *el agente no se registra solo*.
///
/// Si no hay token guardado y no hay secreto de registro, no hay nada que
/// hacer: alguien tiene que registrar el agente. El agente no busca el
/// secreto, no lo pide y no se auto-registra.
/// </summary>
public sealed class AgentRegistrationException : Exception
{
    public AgentRegistrationException(string message)
        : base(message)
    {
    }

    public AgentRegistrationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
