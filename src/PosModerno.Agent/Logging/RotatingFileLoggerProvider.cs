using System.Text;
using Microsoft.Extensions.Logging;

namespace PosModerno.Agent.Logging;

/// <summary>
/// El LOG en un fichero rotado.
///
/// REGLA que fija esta clase: *el log es un log*: va a un fichero con
/// fecha, con nivel y con la categoria, y rota para no llenar el disco.
///
/// Y NUNCA LLEVA EL TOKEN: el ocultador sustituye los secretos antes de
/// escribir la linea.
/// </summary>
public sealed class RotatingFileLoggerProvider : ILoggerProvider
{
    private readonly string _path;
    private readonly long _maxFileSizeBytes;
    private readonly LogLevel _minimumLevel;
    private readonly SecretRedactor? _redactor;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, RotatingFileLogger> _loggers = new(StringComparer.Ordinal);

    private bool _disposed;

    /// <summary>
    /// Crea el proveedor del log.
    /// </summary>
    /// <param name="path">El fichero del log.</param>
    /// <param name="maxFileSizeBytes">El tamano maximo antes de rotar.</param>
    /// <param name="minimumLevel">El nivel minimo que se escribe.</param>
    /// <param name="redactor">El ocultador de secretos.</param>
    public RotatingFileLoggerProvider(
        string path,
        long maxFileSizeBytes,
        LogLevel minimumLevel,
        SecretRedactor? redactor = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFileSizeBytes, 1);

        _path = path;
        _maxFileSizeBytes = maxFileSizeBytes;
        _minimumLevel = minimumLevel;
        _redactor = redactor;

        RotateIfFromAnotherDay();
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
    {
        lock (_gate)
        {
            if (_loggers.TryGetValue(categoryName, out var logger))
            {
                return logger;
            }

            logger = new RotatingFileLogger(categoryName, this);

            _loggers[categoryName] = logger;

            return logger;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
    }

    /// <summary>
    /// Escribe una linea en el log.
    /// </summary>
    internal void Write(string category, LogLevel level, string message, Exception? exception)
    {
        if (_disposed || level < _minimumLevel || level == LogLevel.None)
        {
            return;
        }

        var builder = new StringBuilder();

        builder.Append(DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
        builder.Append(" [").Append(Short(level)).Append("] ");
        builder.Append('(').Append(category).Append(") ");
        builder.Append(message);

        if (exception is not null)
        {
            builder.AppendLine();
            builder.Append(exception);
        }

        var line = builder.ToString();

        if (_redactor is not null)
        {
            line = _redactor.Redact(line);
        }

        lock (_gate)
        {
            var directory = Path.GetDirectoryName(_path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var bytes = Encoding.UTF8.GetBytes(line + Environment.NewLine);

            RotateIfNeeded(bytes.Length);

            using var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }
    }

    /// <summary>
    /// Rota el fichero si la linea no cabe.
    /// </summary>
    private void RotateIfNeeded(int incomingLength)
    {
        var info = new FileInfo(_path);

        if (!info.Exists || info.Length + incomingLength <= _maxFileSizeBytes)
        {
            return;
        }

        Move($"agente-{DateTime.UtcNow:yyyyMMdd-HHmmss}");
    }

    /// <summary>
    /// Rota el fichero si es de otro dia: el log de ayer se archiva con su
    /// fecha.
    /// </summary>
    private void RotateIfFromAnotherDay()
    {
        var info = new FileInfo(_path);

        if (!info.Exists)
        {
            return;
        }

        if (info.LastWriteTimeUtc.Date == DateTime.UtcNow.Date)
        {
            return;
        }

        Move($"agente-{info.LastWriteTimeUtc:yyyyMMdd}");
    }

    /// <summary>
    /// Mueve el log actual a su nombre de archivo y deja el camino libre.
    /// </summary>
    private void Move(string name)
    {
        var directory = Path.GetDirectoryName(_path);
        var target = Path.Combine(directory ?? string.Empty, name + ".log");

        var suffix = 1;

        while (File.Exists(target))
        {
            target = Path.Combine(directory ?? string.Empty, $"{name}-{suffix}.log");
            suffix++;
        }

        File.Move(_path, target);
    }

    private static string Short(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "___",
    };

    /// <summary>
    /// El log de una categoria.
    /// </summary>
    private sealed class RotatingFileLogger : ILogger
    {
        private readonly string _category;
        private readonly RotatingFileLoggerProvider _provider;

        public RotatingFileLogger(string category, RotatingFileLoggerProvider provider)
        {
            _category = category;
            _provider = provider;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            _provider.Write(_category, logLevel, formatter(state, exception), exception);
        }
    }
}
