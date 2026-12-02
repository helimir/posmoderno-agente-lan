using Microsoft.Extensions.Logging;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El DOBLE del log.
///
/// REGLA que fija este doble: *el log se LEE, no se adivina*.
///
/// Cuando una regla dice "el agente lo dice con un motivo", la prueba tiene
/// que poder LEER lo que se dijo: este doble guarda las lineas que el codigo
/// escribio, con su nivel, para que la prueba pueda afirmar sobre ellas.
/// </summary>
public sealed class RecordingLogger<T> : ILogger<T>
{
    /// <summary>Las lineas que se escribieron, en orden.</summary>
    public List<RecordedLog> Entries { get; } = [];

    /// <summary>Solo las lineas de un nivel.</summary>
    public IEnumerable<string> MessagesAt(LogLevel level) =>
        Entries.Where(entry => entry.Level == level).Select(entry => entry.Message);

    /// <summary>Las lineas de ERROR.</summary>
    public IEnumerable<string> Errors => MessagesAt(LogLevel.Error);

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <inheritdoc />
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Entries.Add(new RecordedLog(logLevel, formatter(state, exception), exception));
    }

    /// <summary>Una linea escrita.</summary>
    public sealed record RecordedLog(LogLevel Level, string Message, Exception? Exception);
}
