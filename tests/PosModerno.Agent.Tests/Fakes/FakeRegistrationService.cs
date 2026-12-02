using PosModerno.Agent.Authentication;
using PosModerno.Agent.Registration;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del REGISTRO.
///
/// REGLA que fija este doble: *el bucle se prueba con una credencial ya*.
///
/// El registro en si tiene su propio fichero de pruebas; aqui el bucle solo
/// necesita una credencial.
/// </summary>
public sealed class FakeRegistrationService : IAgentRegistrationService
{
    private readonly AgentCredentials _credentials;

    public FakeRegistrationService(AgentCredentials credentials) => _credentials = credentials;

    public int Calls { get; private set; }

    public Task<AgentCredentials> EnsureRegisteredAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(_credentials);
    }
}
