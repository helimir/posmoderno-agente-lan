using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del CLIENTE de la API.
///
/// REGLA que fija este doble: *el nucleo del agente se prueba sin red*.
///
/// El script permite encadenar respuestas y fallos, para poder comprobar
/// que un 401 para al agente y que un 5xx se reintenta.
/// </summary>
public sealed class FakePrintAgentApiClient : IPrintAgentApiClient
{
    private readonly Queue<object> _heartbeatScript = new();
    private readonly Queue<object> _jobsScript = new();

    /// <summary>Los latidos que se han enviado.</summary>
    public List<HeartbeatRequest> Heartbeats { get; } = [];

    /// <summary>La espera que se ha pedido en cada long-poll.</summary>
    public List<int> JobWaits { get; } = [];

    /// <summary>Los resultados que se han informado.</summary>
    public List<ReportedResult> Results { get; } = [];

    /// <summary>Cuantas veces se ha registrado el agente.</summary>
    public int RegisterCount { get; private set; }

    /// <summary>Cuantas veces se ha rotado el token.</summary>
    public int RotateCount { get; private set; }

    /// <summary>La ultima peticion de registro.</summary>
    public RegisterRequest? LastRegisterRequest { get; private set; }

    /// <summary>Se llama despues de cada latido, con el numero de latido.</summary>
    public Action<int>? AfterHeartbeat { get; set; }

    /// <summary>Se llama despues de informar un resultado.</summary>
    public Action? AfterReport { get; set; }

    /// <summary>La respuesta del registro, si se llega a registrar.</summary>
    public RegisterResponse Registration { get; set; } = new(
            "registered",
            7,
            "caja-01",
            false,
            "el-token",
            20000);

    /// <summary>Los RECHAZOS del registro, uno por llamada.</summary>
    public Queue<Exception> RegistrationFailures { get; } = new();

    public void ScriptHeartbeat(object responseOrException) => _heartbeatScript.Enqueue(responseOrException);

    public void ScriptJobs(object responseOrException) => _jobsScript.Enqueue(responseOrException);

    public Task<RegisterResponse> RegisterAsync(
        RegisterRequest request,
        string registrationSecret,
        CancellationToken cancellationToken)
    {
        RegisterCount++;
        LastRegisterRequest = request;

        if (RegistrationFailures.Count > 0)
        {
            return Task.FromException<RegisterResponse>(RegistrationFailures.Dequeue());
        }

        return Task.FromResult(Registration);
    }

    public Task<HeartbeatResponse> HeartbeatAsync(
        PosModerno.Agent.Authentication.AgentCredentials credentials,
        HeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        Heartbeats.Add(request);

        var scripted = _heartbeatScript.Count > 0 ? _heartbeatScript.Dequeue() : new HeartbeatResponse("ok", 0, 20000, []);

        AfterHeartbeat?.Invoke(Heartbeats.Count);

        return scripted is Exception exception
            ? Task.FromException<HeartbeatResponse>(exception)
            : Task.FromResult((HeartbeatResponse)scripted);
    }

    public Task<JobsResponse> GetJobsAsync(
        PosModerno.Agent.Authentication.AgentCredentials credentials,
        int waitSeconds,
        CancellationToken cancellationToken)
    {
        JobWaits.Add(waitSeconds);

        var scripted = _jobsScript.Count > 0 ? _jobsScript.Dequeue() : new JobsResponse([]);

        return scripted is Exception exception
            ? Task.FromException<JobsResponse>(exception)
            : Task.FromResult((JobsResponse)scripted);
    }

    public Task<PrintResultResponse> ReportResultAsync(
        PosModerno.Agent.Authentication.AgentCredentials credentials,
        int jobId,
        PrintResultRequest request,
        CancellationToken cancellationToken)
    {
        Results.Add(new ReportedResult(jobId, request));

        AfterReport?.Invoke();

        return Task.FromResult(new PrintResultResponse("ok", request.Status == "printed" ? "printed" : "failed"));
    }

    public Task<RotateResponse> RotateAsync(PosModerno.Agent.Authentication.AgentCredentials credentials, CancellationToken cancellationToken)
    {
        RotateCount++;
        return Task.FromResult(new RotateResponse("ok", credentials.AgentId, "el-token-nuevo", "2026-12-01T10:05:00Z"));
    }

    /// <summary>Un resultado informado.</summary>
    public sealed record ReportedResult(int JobId, PrintResultRequest Request);
}
