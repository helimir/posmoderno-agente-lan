using PosModerno.Agent.Configuration;
using PosModerno.Agent.Logging;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Tests.Fakes;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Registration;

/// <summary>
/// El REGISTRO del agente.
///
/// REGLA que fija este fichero: *el registro usa el secreto de UNA VEZ y el
/// secreto no se guarda en ningun sitio*.
///
/// El secreto lo emite el administrador del servidor y rota en cada
/// ejecucion: se entrega al instalador, en mano, y el agente lo consume. Lo
/// que se guarda es el TOKEN, cifrado con DPAPI.
///
/// Y EL AGENTE YA REGISTRADO NO SE VUELVE A REGISTRAR: el token es la
/// credencial, y pedir otro cada vez que arranca el servicio seria una
/// perdida de la ventana de gracia y un reinstalamiento continuo.
/// </summary>
public sealed class AgentRegistrationServiceTests
{
    private readonly FakeTokenStore _tokenStore = new();
    private readonly FakePrintAgentApiClient _api = new();
    private readonly FakeRegistrationSecretCleaner _cleaner = new();
    private readonly SecretRedactor _redactor = new();

    [Fact(DisplayName = "el registro usa el secreto de una vez y guarda el token en el almacen")]
    public async Task The_registration_uses_the_one_time_secret_and_stores_the_token()
    {
        var service = Service(Options(registrationSecret: "el-secreto"));

        var credentials = await service.EnsureRegisteredAsync(CancellationToken.None);

        Assert.Equal(1, _api.RegisterCount);
        Assert.Equal(7, credentials.AgentId);
        Assert.Equal("el-token", credentials.Token);
        Assert.Equal(1, _tokenStore.SaveCount);
    }

    [Fact(DisplayName = "el secreto de registro no se guarda en ningun sitio")]
    public async Task The_registration_secret_is_not_stored_anywhere()
    {
        var service = Service(Options(registrationSecret: "el-secreto-de-una-vez"));

        var credentials = await service.EnsureRegisteredAsync(CancellationToken.None);

        // Ni en la credencial guardada...
        Assert.DoesNotContain("el-secreto-de-una-vez", credentials.Token, StringComparison.Ordinal);
        Assert.DoesNotContain("el-secreto-de-una-vez", credentials.InstanceId, StringComparison.Ordinal);

        // ...ni en el almacen, que solo tiene el token.
        var stored = await _tokenStore.LoadAsync(CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("el-token", stored.Token);

        // Y ademas se pide que se borre de la configuracion.
        Assert.Equal(1, _cleaner.ClearCount);
    }

    [Fact(DisplayName = "un agente ya registrado no se vuelve a registrar")]
    public async Task An_already_registered_agent_is_not_registered_again()
    {
        _tokenStore.Seed(new PosModerno.Agent.Authentication.AgentCredentials(7, "el-token", "caja-01"));

        var service = Service(Options(registrationSecret: "el-secreto"));

        var credentials = await service.EnsureRegisteredAsync(CancellationToken.None);

        Assert.Equal(0, _api.RegisterCount);
        Assert.Equal(0, _tokenStore.SaveCount);
        Assert.Equal("el-token", credentials.Token);
    }

    [Fact(DisplayName = "sin token guardado y sin secreto, el agente no puede hablar: lo dice")]
    public async Task Without_a_token_and_without_a_secret_the_agent_says_it_cannot_talk()
    {
        var service = Service(Options(registrationSecret: ""));

        var exception = await Assert.ThrowsAsync<AgentRegistrationException>(
            () => service.EnsureRegisteredAsync(CancellationToken.None));

        Assert.Contains("secreto", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, _api.RegisterCount);
    }

    [Fact(DisplayName = "el registro declara el nombre, la tienda y la instance_id")]
    public async Task The_registration_declares_the_name_the_store_and_the_instance_id()
    {
        var service = Service(Options(registrationSecret: "el-secreto"));

        await service.EnsureRegisteredAsync(CancellationToken.None);

        var request = _api.LastRegisterRequest!;

        Assert.Equal("Caja del mostrador", request.Name);
        Assert.Equal(1, request.StoreId);
        Assert.Equal("caja-01", request.InstanceId);
    }

    [Fact(DisplayName = "el token se enmascara en el log: el log no lo puede delatar")]
    public async Task The_token_is_masked_for_the_log()
    {
        var service = Service(Options(registrationSecret: "el-secreto"));

        await service.EnsureRegisteredAsync(CancellationToken.None);

        // El token queda declarado como secreto: si algo lo escribiera en el
        // log, saldria enmascarado.
        Assert.Equal("el token es ***", _redactor.Redact("el token es el-token"));
    }

    [Fact(DisplayName = "el servidor rechazo el registro: el agente lo dice con el motivo y no se reintenta")]
    public async Task A_rejected_registration_says_the_reason_and_does_not_retry()
    {
        // EL SERVIDOR dice por que: la tienda no existe.
        _api.RegistrationFailures.Enqueue(new AgentApiException(
            "La tienda 1 no existe: no hay agente que registrar.",
            System.Net.HttpStatusCode.UnprocessableEntity,
            isTransient: false));

        var service = Service(Options(registrationSecret: "el-secreto"));

        var exception = await Assert.ThrowsAsync<AgentRegistrationException>(
            () => service.EnsureRegisteredAsync(CancellationToken.None));

        // El motivo del servidor, tal cual.
        Assert.Contains("La tienda 1 no existe", exception.Message, StringComparison.Ordinal);

        // Y la tienda, que es lo que no se pudo resolver.
        Assert.Contains("tienda 1", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el servidor caido al registrar NO es un rechazo: se reintenta")]
    public async Task A_server_down_while_registering_is_not_a_rejection()
    {
        _api.RegistrationFailures.Enqueue(new AgentApiException(
            "El servidor no pudo servir la peticion.",
            System.Net.HttpStatusCode.ServiceUnavailable,
            isTransient: true));

        var service = Service(Options(registrationSecret: "el-secreto"));

        // Un 5xx es el servidor caido: eso se reintenta, y no se dice que el
        // agente se rinde.
        await Assert.ThrowsAsync<AgentApiException>(
            () => service.EnsureRegisteredAsync(CancellationToken.None));
    }

    private AgentRegistrationService Service(AgentOptions options) =>
        new(
            _tokenStore,
            _api,
            _cleaner,
            options,
            _redactor,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AgentRegistrationService>.Instance);

    private static AgentOptions Options(string registrationSecret) => new()
    {
        RegistrationSecret = registrationSecret,
        Server = new ServerOptions { BaseUrl = "https://pos.ejemplo.com", StoreId = 1 },
        Agent = new AgentIdentityOptions { Name = "Caja del mostrador", InstanceId = "caja-01", PollingSeconds = 25 },
    };
}
