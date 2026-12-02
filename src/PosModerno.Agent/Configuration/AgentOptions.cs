namespace PosModerno.Agent.Configuration;

/// <summary>
/// La CONFIGURACION del agente, tal y como la ve el instalador.
///
/// REGLA que fija esta clase: *la forma es la del README*. El cliente
/// copia `appsettings.example.json` a `appsettings.json` y lo rellena; el
/// agente no tiene ningun secreto en el codigo.
///
/// Y el `RegistrationSecret` es de UN SOLO USO: el agente lo consume en el
/// registro y no lo guarda en ningun sitio.
/// </summary>
public sealed class AgentOptions
{
    /// <summary>El servidor del POS.</summary>
    public ServerOptions Server { get; set; } = new();

    /// <summary>La identidad del agente.</summary>
    public AgentIdentityOptions Agent { get; set; } = new();

    /// <summary>
    /// El secreto de registro de la tienda. Lo emite
    /// `php artisan ops:print-agent-registration-secret {store}`, rota en
    /// cada ejecucion, y el agente NUNCA lo guarda.
    /// </summary>
    public string RegistrationSecret { get; set; } = string.Empty;

    /// <summary>Los destinos de impresion que el agente puede escribir.</summary>
    public List<PrinterOptions> Printers { get; set; } = [];

    /// <summary>
    /// Donde viven el journal, el token en reposo y el log. Vacio = el
    /// directorio por defecto del sistema.
    /// </summary>
    public string DataDirectory { get; set; } = string.Empty;

    /// <summary>Como se guarda el token en reposo.</summary>
    public TokenStoreOptions TokenStore { get; set; } = new();

    /// <summary>Donde y como se escribe el log.</summary>
    public LoggingOptions Logging { get; set; } = new();
}
