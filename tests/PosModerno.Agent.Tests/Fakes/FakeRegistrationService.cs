using PosModerno.Agent.Authentication;
using PosModerno.Agent.Registration;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del REGISTRO.
///
/// REGLA que fija este doble: *el bucle se prueba con una credencial ya*.
///
/// El registro en si tiene su propio fichero de pruebas; aqui el bucle solo
/// necesita una credencial, y a veces un fallo de red para comprobar que el
/// agente no se rinde.
/// </summary>
public sealed class FakeRegistrationService : IAgentRegistrationService
{
    private readonly AgentCredentials _credentials;

    public FakeRegistrationService(AgentCredentials credentials) => _credentials = credentials;

    /// <summary>Los fallos que se lanzan, uno por llamada.</summary>
    public Queue<Exception> Failures { get; } = new();

    public int Calls { get; private set; }

    public Task<AgentCredentials> EnsureRegisteredAsync(CancellationToken cancellationToken)
    {
        Calls++;

        if (Failures.Count > 0)
        {
            return Task.FromException<AgentCredentials>(Failures.Dequeue());
        }

        return Task.FromResult(_credentials);
    }
}
