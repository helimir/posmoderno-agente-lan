namespace PosModerno.Agent.Configuration;

/// <summary>
/// Un DESTINO de impresion del agente.
///
/// REGLA que fija esta clase: *el destino es un dato, y el agente lo aplica*.
///
/// El servidor decide a que destino va cada trabajo (por su `printer_key`) y
/// el agente lo escribe. El agente NO elige destino: si el `printer_key` del
/// trabajo no esta en su inventario, informa del fallo y no imprime en otra
/// impresora.
/// </summary>
public sealed class PrinterOptions
{
    /// <summary>La clave de la impresora: es el `printer_key` del trabajo.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>El nombre de la impresora, para el inventario del latido.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>El transporte: TCP (impresora de red) o COM (puerto serie).</summary>
    public PrinterTransport Transport { get; set; } = PrinterTransport.Tcp;

    /// <summary>El host de la impresora de red. Solo para TCP.</summary>
    public string? Host { get; set; }

    /// <summary>El puerto de la impresora de red. Solo para TCP.</summary>
    public int? Port { get; set; }

    /// <summary>El nombre del puerto serie (`COM3`). Solo para COM.</summary>
    public string? SerialPort { get; set; }

    /// <summary>Los baudios del puerto serie. Solo para COM.</summary>
    public int BaudRate { get; set; } = 9600;

    /// <summary>El perfil ESC/POS, si el administrador lo declara.</summary>
    public string? Profile { get; set; }

    /// <summary>Las columnas del papel, si el administrador lo declara.</summary>
    public int? CharPerLine { get; set; }

    /// <summary>
    /// Los milisegundos que se espera tras escribir los bytes y antes de
    /// cerrar el destino: le da a la impresora a vaciar su buffer interno.
    /// </summary>
    public int SettleMilliseconds { get; set; } = 100;

    /// <summary>El tiempo maximo de la escritura.</summary>
    public int TimeoutMilliseconds { get; set; } = 10000;
}
