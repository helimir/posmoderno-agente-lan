namespace PosModerno.Agent.Printing;

/// <summary>
/// Un fallo de ESCRITURA.
///
/// REGLA que fija esta excepcion: *el agente no reescribe ni improvisa*: si
/// la impresora no acepta los bytes, se informa del fallo y el ticket se
/// vuelve a pedir desde el backoffice.
///
/// Nunca se "corrige" el payload para que quepa: los bytes son del servidor
/// y su hash lo prueba.
/// </summary>
public sealed class PrintWriteException : Exception
{
    public PrintWriteException(string message)
        : base(message)
    {
    }

    public PrintWriteException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
