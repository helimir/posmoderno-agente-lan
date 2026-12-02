using PosModerno.Agent.Authentication;

namespace PosModerno.Agent.Transport;

/// <summary>
/// El CLIENTE de la API del agente.
///
/// REGLA que fija esta interfaz: *cinco endpoints, y el agente SIEMPRE inicia
/// la conexion*.
///
/// El terminal esta en una LAN privada, detras de un NAT: el servidor nunca
/// alcanza al terminal. Por eso no hay push: hay long-poll.
/// </summary>
public interface IPrintAgentApiClient
{
    /// <summary>
    /// Registra al agente con el secreto de UNA VEZ de la tienda.
    /// </summary>
    Task<RegisterResponse> RegisterAsync(
        RegisterRequest request,
        string registrationSecret,
        CancellationToken cancellationToken);

    /// <summary>El latido: dice que esta vivo y declara su inventario.</summary>
    Task<HeartbeatResponse> HeartbeatAsync(
        AgentCredentials credentials,
        HeartbeatRequest request,
        CancellationToken cancellationToken);

    /// <summary>El long-poll: tira de los trabajos y los reclama.</summary>
    Task<JobsResponse> GetJobsAsync(
        AgentCredentials credentials,
        int waitSeconds,
        CancellationToken cancellationToken);

    /// <summary>El resultado: el ticket salio, o fallo.</summary>
    Task<PrintResultResponse> ReportResultAsync(
        AgentCredentials credentials,
        int jobId,
        PrintResultRequest request,
        CancellationToken cancellationToken);

    /// <summary>La rotacion del token.</summary>
    Task<RotateResponse> RotateAsync(AgentCredentials credentials, CancellationToken cancellationToken);
}
