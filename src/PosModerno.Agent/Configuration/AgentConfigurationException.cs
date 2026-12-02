namespace PosModerno.Agent.Configuration;

/// <summary>
/// Un error de CONFIGURACION del agente.
///
/// REGLA que fija esta excepcion: *una configuracion invalida se dice antes de
/// hablar con el servidor*. Un agente que arranca con la configuracion rota
/// y falla despues, en mitad de una venta, es un agente que pierde tickets.
/// </summary>
public sealed class AgentConfigurationException : Exception
{
    public AgentConfigurationException(string message)
        : base(message)
    {
    }

    public AgentConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
