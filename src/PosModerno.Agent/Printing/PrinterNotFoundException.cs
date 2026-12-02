namespace PosModerno.Agent.Printing;

/// <summary>
/// La impresora que el trabajo pide NO esta en el inventario del agente.
///
/// REGLA que fija esta excepcion: *el agente no imprime en otra impresora*.
///
/// El destino es un dato del servidor: si el `printer_key` del trabajo no
/// esta en el inventario del agente, el trabajo se informa como fallido. No
/// se busca "la impresora mas parecida": un ticket fiscal en la impresora
/// equivocada es un problema contable, no un ticket impreso.
/// </summary>
public sealed class PrinterNotFoundException : Exception
{
    public PrinterNotFoundException(string message)
        : base(message)
    {
    }
}
