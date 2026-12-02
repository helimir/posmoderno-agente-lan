using System.Net.Sockets;

namespace PosModerno.Agent.Printing;

/// <summary>
/// El escritor de la IMPRESORA DE RED.
///
/// REGLA que fija esta clase: *los bytes van al socket tal cual*.
///
/// Es el caso de la impresora de red: un socket TCP crudo (el puerto 9100 de
/// facto) donde se escriben los bytes ESC/POS, sin protocolo por encima. No
/// se negotiate nada con la impresora: se le dan los bytes.
///
/// Y LA ESPERA FINAL: despues de escribir, se espera un instante a que la
/// impresora vacie su buffer antes de cerrar. Sin esa espera, una impresora
/// que aun tenga trabajos pendientes se queda sin el ultimo trocito del
/// ticket.
/// </summary>
public sealed class TcpPrinterWriter : IPrinterWriter
{
    private readonly string _host;
    private readonly int _port;
    private readonly TimeSpan _timeout;
    private readonly TimeSpan _settle;

    /// <summary>
    /// Crea el escritor de red.
    /// </summary>
    public TcpPrinterWriter(string host, int port, TimeSpan timeout, TimeSpan settle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);

        _host = host;
        _port = port;
        _timeout = timeout;
        _settle = settle;
    }

    /// <inheritdoc />
    public async Task WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        try
        {
            using var client = new TcpClient();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_timeout);

            await client.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);

            var stream = client.GetStream();

            await stream.WriteAsync(payload, timeout.Token).ConfigureAwait(false);
            await stream.FlushAsync(timeout.Token).ConfigureAwait(false);

            // La impresora necesita un instante para vaciar su buffer.
            if (_settle > TimeSpan.Zero)
            {
                await Task.Delay(_settle, timeout.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // El tiempo se agoto: la impresora no esta o no contesta.
            throw new PrintWriteException(
                $"La impresora de red {_host}:{_port} no respondio a tiempo.");
        }
        catch (Exception exception) when (exception is SocketException or IOException)
        {
            throw new PrintWriteException(
                $"No se pudo escribir en la impresora de red {_host}:{_port}: {exception.Message}",
                exception);
        }
    }
}
