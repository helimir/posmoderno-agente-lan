using Microsoft.Extensions.Logging;
using PosModerno.Agent.Agent;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Journal;
using PosModerno.Agent.Logging;
using PosModerno.Agent.Printing;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Tests.Fakes;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Logging;

/// <summary>
/// El TOKEN Y EL SECRETO EN EL LOG.
///
/// REGLA que fija este fichero: *ni el token ni el secreto de registro
/// aparecen jamas en una linea de log*.
///
/// El log se copia, se adjunta a un ticket de soporte y se queda en un disco.
/// Un token en un log es un token robado: el radio de impacto de la fuga es
/// una caja.
///
/// Y NO BASTA CON "NO LOGRARLO": el ocultador esta ahi precisely por si
/// alguien lo logrea sin querer. Este fichero comprueba las dos cosas: que
/// el flujo completo no deja el token en el log, y que el token esta
/// ENMASCARADO cuando pasa por el log.
/// </summary>
public sealed class SecretLeakageTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    public SecretLeakageTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "ni el token ni el secreto de registro aparecen jams en una linea de log")]
    public async Task Neither_the_token_nor_the_secret_ever_reach_a_log_line()
    {
        const string secret = "el-secreto-de-registro-de-una-vez";
        const string token = "el-token-del-agente";

        var path = Path.Combine(_directory, "agente.log");
        var redactor = new SecretRedactor();

        // El arranque declara el secreto de registro como secreto (lo hace
        // `Program.cs`).
        redactor.Add(secret);

        using var provider = new RotatingFileLoggerProvider(path, 1024 * 1024, LogLevel.Information, redactor);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));

        var tokenStore = new FakeTokenStore();
        var api = new FakePrintAgentApiClient
        {
            Registration = new RegisterResponse("registered", 7, "caja-01", false, token, 20000),
        };

        // 1. El REGISTRO: el servicio declara el token como secreto en cuanto
        //    lo tiene, y lo dice en el log (sin el token).
        var registration = new AgentRegistrationService(
            tokenStore,
            api,
            new FakeRegistrationSecretCleaner(),
            Options(secret),
            redactor,
            factory.CreateLogger<AgentRegistrationService>());

        var credentials = await registration.EnsureRegisteredAsync(CancellationToken.None);

        Assert.Equal(token, credentials.Token);

        // 2. El TRABAJO: el procesador tambien escribe en el log.
        var journal = new JsonlJournalStore(Path.Combine(_directory, "journal.jsonl"));
        var writer = new FakePrinterWriter();
        var resolver = new FakePrinterWriterResolver();
        resolver.Add("TERM-01", writer);

        var processor = new JobProcessor(
            journal,
            resolver,
            api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            factory.CreateLogger<JobProcessor>());

        await processor.ProcessAsync(credentials, Job(token), CancellationToken.None);

        // 3. El log tiene lineas (la prueba no vale si el log esta vacio).
        var content = File.ReadAllText(path);

        Assert.NotEmpty(content);

        // 4. Y en ninguna de ellas esta el token ni el secreto.
        Assert.DoesNotContain(secret, content, StringComparison.Ordinal);
        Assert.DoesNotContain(token, content, StringComparison.Ordinal);

        foreach (var line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.DoesNotContain(token, line, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, line, StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "el token queda enmascarado cuando pasa por el log")]
    public void The_token_is_masked_when_it_goes_through_the_log()
    {
        const string token = "el-token-del-agente";

        var path = Path.Combine(_directory, "agente.log");
        var redactor = new SecretRedactor();
        redactor.Add(token);

        using var provider = new RotatingFileLoggerProvider(path, 1024 * 1024, LogLevel.Information, redactor);
        var logger = provider.CreateLogger("Prueba");

        // Una linea que lleva el token (por un descuido, por un excepcion, por
        // un `ToString()`): lo que se escribe es el enmascarado.
        logger.LogInformation("Se va a usar el token {Token} para hablar con el servidor", token);

        var content = File.ReadAllText(path);

        Assert.DoesNotContain(token, content, StringComparison.Ordinal);
        Assert.Contains("***", content, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el token se declara como secreto en cuanto el agente lo tiene")]
    public async Task The_token_is_declared_as_a_secret_as_soon_as_the_agent_has_it()
    {
        const string token = "el-token-del-agente";

        var redactor = new SecretRedactor();
        var api = new FakePrintAgentApiClient
        {
            Registration = new RegisterResponse("registered", 7, "caja-01", false, token, 20000),
        };

        var registration = new AgentRegistrationService(
            new FakeTokenStore(),
            api,
            new FakeRegistrationSecretCleaner(),
            Options("el-secreto"),
            redactor,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AgentRegistrationService>.Instance);

        await registration.EnsureRegisteredAsync(CancellationToken.None);

        // El token ya esKnown: si alguien lo escribe, sale enmascarado.
        Assert.Equal("Bearer ***", redactor.Redact("Bearer " + token));
    }

    private static AgentOptions Options(string secret) => new()
    {
        RegistrationSecret = secret,
        Server = new ServerOptions { BaseUrl = "https://pos.ejemplo.com", StoreId = 1 },
        Agent = new AgentIdentityOptions { Name = "Caja del mostrador", InstanceId = "caja-01", PollingSeconds = 25 },
    };

    private static PrintJobDto Job(string token)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("TICKET");
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();

        return new PrintJobDto(11, 3, "TERM-01", Convert.ToBase64String(payload), hash, 1, "CP850", 42);
    }
}
