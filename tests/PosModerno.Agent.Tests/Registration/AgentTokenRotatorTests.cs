using System.Text.Json.Nodes;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Tests.Fakes;

namespace PosModerno.Agent.Tests.Registration;

/// <summary>
/// La ROTACION del token.
///
/// REGLA que fija este fichero: *el token nuevo se guarda en el almacen*.
///
/// El token anterior sigue valiendo un rato (ventana de gracia), para que el
/// token nuevo llegue sin dejar la caja muda. Si el agente no lo guardara,
/// habria que volver a registrarlo, y el registro es un reinstalado que mata
/// el token anterior.
/// </summary>
public sealed class AgentTokenRotatorTests
{
    private readonly FakeTokenStore _tokenStore = new();
    private readonly FakePrintAgentApiClient _api = new();

    [Fact(DisplayName = "la rotacion guarda el token nuevo en el almacen")]
    public async Task The_rotation_stores_the_new_token()
    {
        _tokenStore.Seed(new PosModerno.Agent.Authentication.AgentCredentials(7, "el-token-viejo", "caja-01"));

        var rotator = new AgentTokenRotator(
            _tokenStore,
            _api,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AgentTokenRotator>.Instance);

        await rotator.RotateAsync(CancellationToken.None);

        Assert.Equal(1, _api.RotateCount);

        var stored = await _tokenStore.LoadAsync(CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal("el-token-nuevo", stored.Token);
        Assert.Equal(7, stored.AgentId);
        Assert.Equal("caja-01", stored.InstanceId);
    }

    [Fact(DisplayName = "un agente sin token no tiene nada que rotar: lo dice")]
    public async Task An_agent_without_a_token_has_nothing_to_rotate()
    {
        var rotator = new AgentTokenRotator(
            _tokenStore,
            _api,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AgentTokenRotator>.Instance);

        var exception = await Assert.ThrowsAsync<AgentRegistrationException>(
            () => rotator.RotateAsync(CancellationToken.None));

        Assert.Contains("registro", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, _api.RotateCount);
    }
}
