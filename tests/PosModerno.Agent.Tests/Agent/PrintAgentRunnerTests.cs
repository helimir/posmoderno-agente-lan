using Microsoft.Extensions.Options;
using PosModerno.Agent.Agent;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Journal;
using PosModerno.Agent.Tests.Fakes;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Agent;

/// <summary>
/// El BUCLE del agente.
///
/// REGLA que fija este fichero: *el long-poll respeta al servidor*.
///
/// El `wait` se toma del `poll_after_ms` del latido: el servidor dice cada
/// cuanto espera, y el agente espera lo que el servidor dice.
///
/// Y LA REGLA QUE MAS CUESTA: *un 401 es un token REVOCADO y el agente
/// PARA*. No reintenta en bucle, no se auto-registra y no vuelve a pedir el
/// secreto. Un 5xx es otra cosa: el servidor esta caido, y ahi si se
/// reintenta, con espera creciente.
/// </summary>
public sealed class PrintAgentRunnerTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    private readonly FakePrintAgentApiClient _api = new();
    private readonly FakePrinterWriterResolver _writers = new();
    private readonly FakePrinterWriter _writer = new();
    private readonly FakeAsyncDelay _delay = new();
    private readonly JsonlJournalStore _journal;
    private readonly CancellationTokenSource _cancellation = new();

    public PrintAgentRunnerTests()
    {
        Directory.CreateDirectory(_directory);
        _journal = new JsonlJournalStore(Path.Combine(_directory, "journal.jsonl"));
        _writers.Add("TERM-01", _writer);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        _cancellation.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el long-poll espera lo que dice el latido del servidor")]
    public async Task The_long_poll_waits_what_the_heartbeat_says()
    {
        _api.ScriptHeartbeat(new HeartbeatResponse("ok", 0, 20000, []));
        _api.ScriptJobs(new JobsResponse([]));

        await RunUntilCancelledAsync(heartbeats: 1);

        Assert.Equal(20, Assert.Single(_api.JobWaits));
    }

    [Fact(DisplayName = "un 401 es un token revocado: el agente PARA y no reintenta")]
    public async Task A_401_is_a_revoked_token_and_the_agent_stops()
    {
        _api.ScriptHeartbeat(new AgentRevokedException("token invalido"));

        var outcome = await CreateRunner().RunAsync(_cancellation.Token);

        Assert.Equal(AgentRunOutcome.Revoked, outcome);
        Assert.Single(_api.Heartbeats);
        Assert.Empty(_api.JobWaits);
    }

    [Fact(DisplayName = "un 5xx no se confunde con un 401: el agente reintenta con espera creciente")]
    public async Task A_5xx_is_retried_with_a_growing_wait()
    {
        _api.ScriptHeartbeat(new AgentApiException("caido", System.Net.HttpStatusCode.ServiceUnavailable, isTransient: true));
        _api.ScriptHeartbeat(new AgentApiException("caido", System.Net.HttpStatusCode.ServiceUnavailable, isTransient: true));
        _api.ScriptHeartbeat(new HeartbeatResponse("ok", 0, 20000, []));

        await RunUntilCancelledAsync(heartbeats: 3);

        Assert.Equal(3, _api.Heartbeats.Count);
        Assert.Equal(2, _delay.Waits.Count);
        Assert.True(_delay.Waits[1] > _delay.Waits[0], "La espera tiene que crecer.");
    }

    [Fact(DisplayName = "un 403 no es un token revocado: el agente espera y sigue")]
    public async Task A_403_is_not_a_revoked_token()
    {
        _api.ScriptHeartbeat(new AgentForbiddenException("el canal esta apagado"));

        await RunUntilCancelledAsync(heartbeats: 2);

        Assert.Equal(2, _api.Heartbeats.Count);
    }

    [Fact(DisplayName = "el latido declara el inventario de impresoras y lo que el agente puede hacer")]
    public async Task The_heartbeat_declares_the_inventory_and_the_capabilities()
    {
        _api.ScriptHeartbeat(new HeartbeatResponse("ok", 0, 20000, []));
        _api.ScriptJobs(new JobsResponse([]));

        await RunUntilCancelledAsync(heartbeats: 1);

        var heartbeat = Assert.Single(_api.Heartbeats);

        var printer = Assert.Single(heartbeat.Printers);
        Assert.Equal("TERM-01", printer.Key);
        Assert.Equal("Termica mostrador", printer.Name);

        Assert.Contains("escpos", heartbeat.Capabilities);
        Assert.Contains("tcp", heartbeat.Capabilities);
    }

    [Fact(DisplayName = "el agente imprime los trabajos que le llegan y avisa del resultado")]
    public async Task The_agent_prints_the_jobs_it_receives_and_reports_the_result()
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("TICKET");
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();

        _api.ScriptHeartbeat(new HeartbeatResponse("ok", 1, 20000, []));
        _api.ScriptJobs(new JobsResponse(
        [
            new PrintJobDto(11, 3, "TERM-01", Convert.ToBase64String(payload), hash, 1, "CP850", 42),
        ]));

        // El bucle se para cuando el resultado ya esta informado: el trabajo
        // entero se ha procesado.
        _api.AfterReport = () => _cancellation.Cancel();

        await CreateRunner().RunAsync(_cancellation.Token);

        Assert.Equal(payload, Assert.Single(_writer.Payloads));

        var reported = Assert.Single(_api.Results);
        Assert.Equal(11, reported.JobId);
        Assert.Equal("printed", reported.Request.Status);
        Assert.Equal(hash, reported.Request.PayloadSha256);
    }

    [Fact(DisplayName = "un fallo de red al registrar se reintenta: el agente no se rinde")]
    public async Task A_network_failure_while_registering_is_retried()
    {
        var registration = new FakeRegistrationService(new AgentCredentials(7, "el-token", "caja-01"));
        registration.Failures.Enqueue(new HttpRequestException("no hay red"));

        _api.ScriptHeartbeat(new HeartbeatResponse("ok", 0, 20000, []));
        _api.ScriptJobs(new JobsResponse([]));

        await RunUntilCancelledAsync(heartbeats: 1, registration);

        Assert.Equal(2, registration.Calls);
        Assert.Single(_api.Heartbeats);
        Assert.Single(_delay.Waits);
    }

    [Fact(DisplayName = "el agente no pudo hablar con el servidor: lo dice con el motivo y nombra al servidor")]
    public async Task The_agent_says_which_server_it_could_not_talk_to_and_why()
    {
        var registration = new FakeRegistrationService(new AgentCredentials(7, "el-token", "caja-01"));
        registration.Failures.Enqueue(new HttpRequestException("Connection refused"));

        _api.ScriptHeartbeat(new HeartbeatResponse("ok", 0, 20000, []));
        _api.ScriptJobs(new JobsResponse([]));

        var logger = new RecordingLogger<PrintAgentRunner>();

        await RunUntilCancelledAsync(heartbeats: 1, registration, logger);

        // El motivo Y el servidor: un aviso sin servidor no dice nada.
        var message = Assert.Single(
            logger.Errors,
            line => line.Contains("servidor", StringComparison.OrdinalIgnoreCase));

        Assert.Contains("pos.ejemplo.com", message, StringComparison.Ordinal);
        Assert.Contains("Connection refused", message, StringComparison.Ordinal);
    }

    private async Task RunUntilCancelledAsync(
        int heartbeats,
        FakeRegistrationService? registration = null,
        RecordingLogger<PrintAgentRunner>? logger = null)
    {
        var calls = 0;

        _api.AfterHeartbeat = _ =>
        {
            calls++;

            if (calls >= heartbeats)
            {
                _cancellation.Cancel();
            }
        };

        await CreateRunner(registration, logger).RunAsync(_cancellation.Token);
    }

    private PrintAgentRunner CreateRunner(
        FakeRegistrationService? registration = null,
        RecordingLogger<PrintAgentRunner>? logger = null)
    {
        registration ??= new FakeRegistrationService(new AgentCredentials(7, "el-token", "caja-01"));

        var processor = new JobProcessor(
            _journal,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(Options()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        return new PrintAgentRunner(
            registration,
            _api,
            processor,
            Microsoft.Extensions.Options.Options.Create(Options()),
            (Microsoft.Extensions.Logging.ILogger<PrintAgentRunner>?)logger
                ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<PrintAgentRunner>.Instance,
            _delay);
    }

    private static AgentOptions Options() => new()
    {
        Server = new ServerOptions { BaseUrl = "https://pos.ejemplo.com", StoreId = 1 },
        Agent = new AgentIdentityOptions { Name = "Caja del mostrador", InstanceId = "caja-01", PollingSeconds = 25 },
        Printers =
        [
            new PrinterOptions
            {
                Key = "TERM-01",
                Name = "Termica mostrador",
                Transport = PrinterTransport.Tcp,
                Host = "192.168.1.50",
                Port = 9100,
            },
        ],
    };
}
