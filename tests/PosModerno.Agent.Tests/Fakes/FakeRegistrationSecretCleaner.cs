using PosModerno.Agent.Configuration;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del LIMPIADOR del secreto.
///
/// REGLA que fija este doble: *el agente pide que el secreto se borre de la
/// configuracion, y lo dice si no puede*.
/// </summary>
public sealed class FakeRegistrationSecretCleaner : IRegistrationSecretCleaner
{
    public int ClearCount { get; private set; }

    public Task<bool> ClearAsync(CancellationToken cancellationToken)
    {
        ClearCount++;
        return Task.FromResult(true);
    }
}
