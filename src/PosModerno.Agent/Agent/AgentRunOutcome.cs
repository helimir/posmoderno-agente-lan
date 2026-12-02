namespace PosModerno.Agent.Agent;

/// <summary>
/// COMO termino el bucle del agente.
///
/// REGLA que fija este enum: *parar por un token revocado no es lo mismo que
/// parar porque alguien lo pidio*.
///
/// `Revoked` es una decision del operador: el agente se queda quieto y lo
/// dice en el log. `Cancelled` es el apagado normal del servicio.
/// </summary>
public enum AgentRunOutcome
{
    /// <summary>El bucle termino porque se cancelo (apagado del servicio).</summary>
    Cancelled = 0,

    /// <summary>El bucle termino porque el token esta revocado: el agente PARA.</summary>
    Revoked = 1,

    /// <summary>El bucle no pudo ni empezar: el agente no tiene credencial.</summary>
    Failed = 2,
}
