using System.IO.Ports;

namespace PosModerno.Agent.Printing;

/// <summary>
/// El escritor del PUERTO SERIE (COM).
///
/// REGLA que fija esta clase: *los mismos bytes que el escritor de red*.
///
/// Es el caso de la termica USB del mostrador, expuesta como un puerto COM
/// por un driver que acepta ESC/POS en crudo. El agente no habla con el
/// driver: abre el puerto y escribe.
///
/// Y FUERA DE WINDOWS NO HAY PUERTOS SERIE: la clase falla con un motivo
/// claro, en vez de tragarse el error. Un agente que "funciona" en Linux
/// escribiendo en ningun sitio seria un agente que pierde tickets en
/// silencio.
/// </summary>
public sealed class SerialPrinterWriter : IPrinterWriter
{
    private readonly string _portName;
    private readonly int _baudRate;
    private readonly TimeSpan _settle;

    /// <summary>
    /// Crea el escritor de puerto serie.
    /// </summary>
    public SerialPrinterWriter(string portName, int baudRate, TimeSpan settle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(portName);
        ArgumentOutOfRangeException.ThrowIfLessThan(baudRate, 1);

        _portName = portName;
        _baudRate = baudRate;
        _settle = settle;
    }

    /// <inheritdoc />
    public Task WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var port = new SerialPort(_portName, _baudRate)
            {
                // Los bytes van CRUDOS: el que habla ESC/POS es el driver.
                DtrEnable = true,
                RtsEnable = true,
            };

            port.Open();

            // Los bytes van CRUDOS, sin copiar y sin reinterpretar.
            port.BaseStream.Write(payload.Span);
            port.BaseStream.Flush();

            // La impresora necesita un instante para vaciar su buffer.
            if (_settle > TimeSpan.Zero)
            {
                Thread.Sleep(_settle);
            }

            return Task.CompletedTask;
        }
        catch (PlatformNotSupportedException exception)
        {
            throw new PrintWriteException(
                $"El puerto serie {_portName} no existe en este sistema: el destino COM es de Windows.",
                exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new PrintWriteException(
                $"No se pudo escribir en el puerto serie {_portName}: {exception.Message}",
                exception);
        }
    }
}
