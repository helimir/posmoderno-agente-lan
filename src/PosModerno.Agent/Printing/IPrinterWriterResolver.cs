namespace PosModerno.Agent.Printing;

/// <summary>
/// El RESOLUTOR de impresoras.
///
/// REGLA que fija esta interfaz: *el trabajo se escribe en la impresora que
/// el servidor pide, y en ninguna otra*.
///
/// Si el `printer_key` del trabajo no esta en el inventario del agente, el
/// trabajo se informa como fallido. No se busca "la impresora mas parecida":
/// un comprobante en la impresora equivocada es un problema contable.
/// </summary>
public interface IPrinterWriterResolver
{
    /// <summary>Devuelve el escritor de la impresora pedida.</summary>
    /// <exception cref="PrinterNotFoundException">La impresora no esta en el inventario.</exception>
    IPrinterWriter Resolve(string printerKey);
}
