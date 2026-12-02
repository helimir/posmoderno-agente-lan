namespace PosModerno.Agent.Service;

/// <summary>
/// Los COMANDOS del ejecutable.
///
/// REGLA que fija este enum: *un binario, dos modos*.
///
/// El mismo ejecutable se instala como servicio de Windows y se ejecuta en
/// consola (`--console`) para que el tecnico del cliente pueda depurar.
/// </summary>
public enum AgentCommand
{
    /// <summary>Trabaja: como servicio de Windows o en consola.</summary>
    Console = 0,

    /// <summary>Instala el servicio de Windows.</summary>
    Install = 1,

    /// <summary>Elimina el servicio de Windows.</summary>
    Uninstall = 2,

    /// <summary>Arranca el servicio de Windows.</summary>
    Start = 3,

    /// <summary>Para el servicio de Windows.</summary>
    Stop = 4,

    /// <summary>Pregunta por el estado del servicio de Windows.</summary>
    Status = 5,

    /// <summary>Rota el token del agente.</summary>
    Rotate = 6,

    /// <summary>Muestra el uso.</summary>
    Help = 7,
}
