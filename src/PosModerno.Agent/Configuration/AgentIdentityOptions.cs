namespace PosModerno.Agent.Configuration;

/// <summary>
/// La IDENTIDAD del agente.
///
/// REGLA que fija esta clase: *la `InstanceId` es la identidad y el nombre es
/// una etiqueta*.
///
/// Dos instalaciones con el mismo nombre NO se pisan; un re-registro de la
/// MISMA `InstanceId` es el terminal reinstalado y mata el token anterior.
/// </summary>
public sealed class AgentIdentityOptions
{
    /// <summary>La etiqueta del agente. Es una etiqueta, no una clave.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// El identificador ESTABLE de la instalacion. Es lo que permite
    /// reconocer un terminal reinstalado.
    /// </summary>
    public string InstanceId { get; set; } = string.Empty;

    /// <summary>
    /// El intervalo de espera del long-poll ANTES de conocer el
    /// `poll_after_ms` del servidor. A partir de la primera respuesta, manda
    /// el servidor.
    /// </summary>
    public int PollingSeconds { get; set; } = 25;

    /// <summary>
    /// Si el agente borra el secreto de registro de `appsettings.json`
    /// despues de usarlo. El secreto es de un solo uso y no se guarda en
    /// ningun sitio.
    /// </summary>
    public bool ClearRegistrationSecretAfterUse { get; set; } = true;

    /// <summary>
    /// Cada cuantas horas el agente rota su token. Cero (el defecto) = nunca:
    /// la rotacion la decide el operador.
    /// </summary>
    public int RotateTokenAfterHours { get; set; }
}
