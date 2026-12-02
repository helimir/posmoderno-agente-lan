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
///
/// Y EL DOBLE DE LA MUERTE: `FailAfterWrite` escribe los bytes y DESPUES
/// lanza. Es la muerte entre el papel y el journal: el papel salio, y el
/// agente no llega a enterarse.
/// </summary>
public sealed class FakePrinterWriter : IPrinterWriter
{
    private readonly Exception? _failure;
    private readonly bool _failAfterWrite;

    public FakePrinterWriter(Exception? failure = null, bool failAfterWrite = false)
    {
        _failure = failure;
        _failAfterWrite = failAfterWrite;
    }

    /// <summary>Los payloads que ha recibido, en orden.</summary>
    public List<byte[]> Payloads { get; } = [];

    /// <summary>Se llama en el momento de escribir, con los bytes que van a salir.</summary>
    public Action<ReadOnlyMemory<byte>>? OnWrite { get; set; }

    public int WriteCount => Payloads.Count;

    public Task WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (_failure is not null && !_failAfterWrite)
        {
            throw _failure;
        }

        Payloads.Add(payload.ToArray());
        OnWrite?.Invoke(payload);

        if (_failure is not null && _failAfterWrite)
        {
            // El papel salio y el agente se muere aqui.
            throw _failure;
        }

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
