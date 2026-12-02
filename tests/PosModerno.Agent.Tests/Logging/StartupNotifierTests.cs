using Microsoft.Extensions.Logging;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Logging;

namespace PosModerno.Agent.Tests.Logging;

/// <summary>
/// El AVISO DE ARRANQUE.
///
/// REGLA que fija este fichero: *si el canal va en claro, el agente lo dice
/// EN VOZ ALTA en el log de arranque*.
///
/// El aviso dice tres cosas: que va en CLARO, POR QUE se permite (el
/// loopback: el trafico no sale de la maquina) y A QUIEN va (el host). Un
/// aviso que no dice a quien va no sirve de nada: el que lee el log tiene que
/// saber que servidor es el que esta en claro.
///
/// Y EL AVISO NO SE INVENTA CUANDO NO HAY EXCEPCION: con `https://` el log de
/// arranque no dice nada, porque no hay nada que avisar.
/// </summary>
public sealed class StartupNotifierTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    private readonly string _logPath;

    public StartupNotifierTests()
    {
        Directory.CreateDirectory(_directory);
        _logPath = Path.Combine(_directory, "agente.log");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el arranque dice EN VOZ ALTA que el servidor va en claro, y a quien")]
    public void The_startup_says_loudly_that_the_server_is_in_clear_and_to_whom()
    {
        using var provider = new RotatingFileLoggerProvider(_logPath, 1024 * 1024, LogLevel.Information);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));

        var notifier = new StartupNotifier(factory.CreateLogger<StartupNotifier>());

        notifier.Report(Options("http://localhost:8000"), "Development");

        var content = File.ReadAllText(_logPath);

        // El aviso existe...
        Assert.NotEmpty(content);

        // ...dice que va en claro...
        Assert.Contains("CLARO", content, StringComparison.Ordinal);

        // ...dice por que se permite...
        Assert.Contains("LOOPBACK", content, StringComparison.Ordinal);

        // ...y dice A QUIEN va.
        Assert.Contains("localhost", content, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "con https el log de arranque no dice nada: no hay nada que avisar")]
    public void With_https_the_startup_log_says_nothing()
    {
        using var provider = new RotatingFileLoggerProvider(_logPath, 1024 * 1024, LogLevel.Information);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));

        var notifier = new StartupNotifier(factory.CreateLogger<StartupNotifier>());

        notifier.Report(Options("https://pos.ejemplo.com"), "Production");

        Assert.False(File.Exists(_logPath));
    }

    [Fact(DisplayName = "con la excepcion apagada, el arranque no dice nada: el agente ni arranca")]
    public void With_the_exception_off_the_startup_says_nothing()
    {
        using var provider = new RotatingFileLoggerProvider(_logPath, 1024 * 1024, LogLevel.Information);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));

        var notifier = new StartupNotifier(factory.CreateLogger<StartupNotifier>());

        notifier.Report(Options("http://localhost:8000"), "Production");

        Assert.False(File.Exists(_logPath));
    }

    private static AgentOptions Options(string baseUrl) => new()
    {
        Server = new ServerOptions { BaseUrl = baseUrl, StoreId = 1 },
        Agent = new AgentIdentityOptions { Name = "Caja del mostrador", InstanceId = "caja-01", PollingSeconds = 25 },
    };
}
