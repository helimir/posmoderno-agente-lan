namespace PosModerno.Agent.Authentication;

/// <summary>
/// El AMBITO de proteccion del token en reposo.
///
/// REGLA que fija este enum: *el token se protege con la clave del SISTEMA*,
/// por usuario o por maquina.
///
/// Se declara aqui, y no se usa el tipo de la biblioteca, para que el
/// NUCLEO del agente no dependa de un tipo que solo existe en Windows: el
/// nucleo es portable y la proteccion es de Windows.
/// </summary>
public enum TokenProtectionScope
{
    /// <summary>
    /// La clave de la maquina: el token lo puede leer el servicio, y solo el.
    /// Es lo que corresponde a un servicio de Windows.
    /// </summary>
    LocalMachine = 0,

    /// <summary>
    /// La clave del usuario: el token solo lo puede leer el usuario que lo
    /// guardo.
    /// </summary>
    CurrentUser = 1,
}
