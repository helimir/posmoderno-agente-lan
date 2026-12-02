using PosModerno.Agent.Authentication;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del ALMACEN del token.
///
/// REGLA que fija este doble: *guarda lo que se le da, en memoria*.
///
/// El token en reposo de verdad es DPAPI, y DPAPI no existe fuera de
/// Windows: las pruebas del nucleo no pueden depender de el.
/// </summary>
public sealed class FakeTokenStore : ITokenStore
{
    private AgentCredentials? _credentials;

    public int SaveCount { get; private set; }

    public int ClearCount { get; private set; }

    public Task<AgentCredentials?> LoadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_credentials);

    /// <summary>Deja una credencial sin contar como guardado.</summary>
    public void Seed(AgentCredentials credentials) => _credentials = credentials;

    public Task SaveAsync(AgentCredentials credentials, CancellationToken cancellationToken)
    {
        _credentials = credentials;
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        _credentials = null;
        ClearCount++;
        return Task.CompletedTask;
    }
}
