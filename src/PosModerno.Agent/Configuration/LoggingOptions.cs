using Microsoft.Extensions.Logging;

namespace PosModerno.Agent.Configuration;

/// <summary>
/// El LOG del agente.
///
/// REGLA que fija esta clase: *el log es un log*: va a un fichero rotado, con
/// fecha, y NUNCA lleva el token ni el secreto de registro.
/// </summary>
public sealed class LoggingOptions
{
    /// <summary>
    /// Donde vive el log. Vacio = `{DataDirectory}`.
    /// </summary>
    public string Directory { get; set; } = string.Empty;

    /// <summary>
    /// El tamano maximo del fichero antes de rotarlo.
    /// </summary>
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>El nivel minimo que se escribe.</summary>
    public LogLevel MinimumLevel { get; set; } = LogLevel.Information;
}
