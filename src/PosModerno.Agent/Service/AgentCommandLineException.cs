namespace PosModerno.Agent.Service;

/// <summary>
/// Un comando que no existe.
///
/// REGLA que fija esta excepcion: *un comando que no se conoce no se
/// adivina*. Se dice cual es el uso y se sale.
/// </summary>
public sealed class AgentCommandLineException : Exception
{
    public AgentCommandLineException(string message)
        : base(message)
    {
    }
}
