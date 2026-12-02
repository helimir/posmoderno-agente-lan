using PosModerno.Agent.Printing;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del ESCRITOR.
///
/// REGLA que fija este doble: *recuerda los bytes que le dao*.
///
/// El escritor de verdad escribe en una impresora; una prueba no tiene
/// impresora. Lo que la prueba necesita comprobar es que los bytes que
/// llegan al escritor son EXACTAMENTE los del trabajo, sin una linea mas ni
/// una menos.
/// </summary>
public sealed class FakePrinterWriter : IPrinterWriter
{
    private readonly Exception? _failure;

    public FakePrinterWriter(Exception? failure = null) => _failure = failure;

    /// <summary>Los payloads que ha recibido, en orden.</summary>
    public List<byte[]> Payloads { get; } = [];

    public int WriteCount => Payloads.Count;

    public Task WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (_failure is not null)
        {
            throw _failure;
        }

        Payloads.Add(payload.ToArray());

        return Task.CompletedTask;
    }
}

/// <summary>
/// El doble del RESOLUTOR de impresoras.
///
/// REGLA que fija este doble: *el agente no imprime en una impresora que no
/// ha pedido el trabajo*.
/// </summary>
public sealed class FakePrinterWriterResolver : IPrinterWriterResolver
{
    private readonly Dictionary<string, IPrinterWriter> _writers = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string key, IPrinterWriter writer) => _writers[key] = writer;

    public IPrinterWriter Resolve(string printerKey)
    {
        if (_writers.TryGetValue(printerKey, out var writer))
        {
            return writer;
        }

        throw new PrinterNotFoundException($"El agente no tiene la impresora '{printerKey}'.");
    }
}
