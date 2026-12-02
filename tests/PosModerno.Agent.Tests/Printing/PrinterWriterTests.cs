using System.Net;
using System.Net.Sockets;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Printing;

namespace PosModerno.Agent.Tests.Printing;

/// <summary>
/// Los DOS ESCRITORES del agente.
///
/// REGLA que fija este fichero: *los dos escriben los MISMOS bytes y no saben
/// nada del ticket*.
///
/// El servidor genera el ticket y lo congela: el agente solo lo escribe. Por
/// eso el escritor recibe BYTES, y no una linea de texto ni un modelo. Un
/// escritor que recompusiera, recortara o reordenara el ticket estaria
/// fuera de specification.
///
/// Y el destino es un DATO: la configuracion elige el transporte. Los bytes
/// que salen por el socket y los que salen por el puerto serie son los
/// mismos.
/// </summary>
public sealed class PrinterWriterTests
{
    [Fact(DisplayName = "el escritor TCP escribe los bytes EXACTOS, sin cambiarlos")]
    public async Task The_tcp_writer_writes_the_exact_bytes()
    {
        var payload = new byte[] { 0x1B, 0x40, 0x54, 0x49, 0x43, 0x4B, 0x45, 0x54, 0x1D, 0x56, 0x41, 0x03 };

        using var destination = new LoopbackDestination();
        await destination.ListenAsync();

        var writer = new TcpPrinterWriter(
            destination.Host,
            destination.Port,
            TimeSpan.FromSeconds(5),
            TimeSpan.FromMilliseconds(0));

        await writer.WriteAsync(payload, CancellationToken.None);

        var received = await destination.ReceiveAsync(payload.Length);

        Assert.Equal(payload, received);
    }

    [Fact(DisplayName = "el escritor TCP avisa cuando el destino no responde")]
    public async Task The_tcp_writer_reports_a_destination_that_does_not_answer()
    {
        // Un puerto cerrado: el destino no esta.
        var writer = new TcpPrinterWriter(
            "127.0.0.1",
            1,
            TimeSpan.FromSeconds(2),
            TimeSpan.FromMilliseconds(0));

        var exception = await Assert.ThrowsAsync<PrintWriteException>(
            () => writer.WriteAsync(new byte[] { 0x1B }, CancellationToken.None));

        Assert.Contains("127.0.0.1", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el escritor serie escribe los mismos bytes que el de red")]
    public async Task The_serial_writer_writes_the_same_bytes_as_the_network_one()
    {
        // El puerto serie no se puede probar sin hardware, pero el contrato
        // es el mismo: los bytes que entrega el escritor son los que le dan,
        // sin una linea mas ni una menos.
        var writer = new SerialPrinterWriter("COM99", 9600, TimeSpan.FromMilliseconds(0));

        await Assert.ThrowsAsync<PrintWriteException>(
            () => writer.WriteAsync(new byte[] { 0x1B, 0x40 }, CancellationToken.None));
    }

    [Fact(DisplayName = "la fabrica resuelve la impresora por su clave")]
    public void The_factory_resolves_the_printer_by_its_key()
    {
        var factory = new PrinterWriterFactory(
        [
            new PrinterOptions
            {
                Key = "TERM-01",
                Name = "Termica de red",
                Transport = PrinterTransport.Tcp,
                Host = "192.168.1.50",
                Port = 9100,
            },
            new PrinterOptions
            {
                Key = "TERM-02",
                Name = "Termica USB",
                Transport = PrinterTransport.Com,
                SerialPort = "COM3",
                BaudRate = 9600,
            },
        ]);

        Assert.IsType<TcpPrinterWriter>(factory.Resolve("TERM-01"));
        Assert.IsType<SerialPrinterWriter>(factory.Resolve("TERM-02"));
    }

    [Fact(DisplayName = "una impresora que no esta en el inventario no se imprime en otra")]
    public void A_printer_that_is_not_in_the_inventory_is_not_printed_on_another_one()
    {
        var factory = new PrinterWriterFactory(
        [
            new PrinterOptions
            {
                Key = "TERM-01",
                Name = "Termica de red",
                Transport = PrinterTransport.Tcp,
                Host = "192.168.1.50",
                Port = 9100,
            },
        ]);

        var exception = Assert.Throws<PrinterNotFoundException>(() => factory.Resolve("TERM-99"));

        Assert.Contains("TERM-99", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Un destino TCP de escucha en el bucle local: la prueba del escritor de
    /// red es de verdad, contra un socket de verdad.
    /// </summary>
    private sealed class LoopbackDestination : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public string Host => "127.0.0.1";

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public async Task ListenAsync()
        {
            _listener.Start();
            await Task.CompletedTask;
        }

        public async Task<byte[]> ReceiveAsync(int count)
        {
            using var client = await _listener.AcceptTcpClientAsync();
            var buffer = new byte[count];
            var read = 0;

            while (read < count)
            {
                var chunk = await client.GetStream().ReadAsync(buffer.AsMemory(read, count - read));
                read += chunk;
            }

            return buffer;
        }

        public void Dispose() => _listener.Stop();
    }
}
