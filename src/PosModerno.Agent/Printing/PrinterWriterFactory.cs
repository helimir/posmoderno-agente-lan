using PosModerno.Agent.Configuration;

namespace PosModerno.Agent.Printing;

/// <summary>
/// La FABRICA de escritores.
///
/// REGLA que fija esta clase: *la configuracion elige el transporte, y el
/// trabajo se escribe en la impresora que el servidor pide*.
///
/// El servidor decide a que destino va cada trabajo (por su `printer_key`) y
/// el agente lo aplica: si el `printer_key` no esta en el inventario, el
/// trabajo se informa como fallido y NO se imprime en otra impresora.
/// </summary>
public sealed class PrinterWriterFactory : IPrinterWriterResolver
{
    private readonly Dictionary<string, IPrinterWriter> _writers;

    /// <summary>
    /// Crea la fabrica con el inventario declarado en la configuracion.
    /// </summary>
    public PrinterWriterFactory(IEnumerable<PrinterOptions> printers)
    {
        ArgumentNullException.ThrowIfNull(printers);

        _writers = new Dictionary<string, IPrinterWriter>(StringComparer.OrdinalIgnoreCase);

        foreach (var printer in printers)
        {
            if (string.IsNullOrWhiteSpace(printer.Key))
            {
                continue;
            }

            _writers[printer.Key.Trim()] = Create(printer);
        }
    }

    /// <summary>
    /// Devuelve el escritor de la impresora pedida.
    /// </summary>
    /// <exception cref="PrinterNotFoundException">
    /// La impresora no esta en el inventario del agente.
    /// </exception>
    public IPrinterWriter Resolve(string printerKey)
    {
        if (string.IsNullOrWhiteSpace(printerKey))
        {
            throw new PrinterNotFoundException(
                "El trabajo no dice a que impresora va: no se puede escribir.");
        }

        if (_writers.TryGetValue(printerKey.Trim(), out var writer))
        {
            return writer;
        }

        throw new PrinterNotFoundException(
            $"El trabajo pide la impresora '{printerKey}' y el agente no la tiene en su inventario: " +
            "no se imprime en ninguna otra.");
    }

    private static IPrinterWriter Create(PrinterOptions printer) => printer.Transport switch
    {
        PrinterTransport.Tcp => new TcpPrinterWriter(
            printer.Host ?? throw new AgentConfigurationException(
                $"La impresora '{printer.Key}' necesita un Host."),
            printer.Port ?? throw new AgentConfigurationException(
                $"La impresora '{printer.Key}' necesita un Port."),
            TimeSpan.FromMilliseconds(printer.TimeoutMilliseconds),
            TimeSpan.FromMilliseconds(printer.SettleMilliseconds)),

        PrinterTransport.Com => new SerialPrinterWriter(
            printer.SerialPort ?? throw new AgentConfigurationException(
                $"La impresora '{printer.Key}' necesita un SerialPort."),
            printer.BaudRate,
            TimeSpan.FromMilliseconds(printer.SettleMilliseconds)),

        _ => throw new AgentConfigurationException(
            $"La impresora '{printer.Key}' tiene un transporte desconocido."),
    };
}
