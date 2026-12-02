using Microsoft.Extensions.Logging;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Logging;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Registration;

/// <summary>
/// El REGISTRO con el secreto de UNA VEZ.
///
/// REGLA que fija esta clase: *el token se guarda cifrado y el secreto no se
/// guarda en ningun sitio*.
///
/// El secreto de registro lo emite el administrador del servidor
/// (`php artisan ops:print-agent-registration-secret {store}`) y rota en
/// cada ejecucion: se entrega al instalador, en mano.
///
/// El agente lo consume en el registro, guarda el TOKEN en el almacen
/// (cifrado con DPAPI) y pide que el secreto se borre de la configuracion.
/// Ni el almacen, ni el journal, ni el log guardan el secreto.
///
/// Y EL AGENTE YA REGISTRADO NO SE VUELVE A REGISTRAR: pedir un token
/// nuevo en cada arranque seria un reinstalamiento continuo, y mataria el
/// token anterior sin que nadie lo pidiera.
/// </summary>
public sealed class AgentRegistrationService : IAgentRegistrationService
{
    private readonly ITokenStore _tokenStore;
    private readonly IPrintAgentApiClient _api;
    private readonly IRegistrationSecretCleaner _cleaner;
    private readonly AgentOptions _options;
    private readonly SecretRedactor _redactor;
    private readonly ILogger<AgentRegistrationService> _logger;

    /// <summary>
    /// Crea el servicio de registro.
    /// </summary>
    public AgentRegistrationService(
        ITokenStore tokenStore,
        IPrintAgentApiClient api,
        IRegistrationSecretCleaner cleaner,
        AgentOptions options,
        SecretRedactor redactor,
        ILogger<AgentRegistrationService> logger)
    {
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _cleaner = cleaner ?? throw new ArgumentNullException(nameof(cleaner));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _redactor = redactor ?? throw new ArgumentNullException(nameof(redactor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<AgentCredentials> EnsureRegisteredAsync(CancellationToken cancellationToken)
    {
        var known = await _tokenStore.LoadAsync(cancellationToken).ConfigureAwait(false);

        if (known is not null)
        {
            // El token no se escribe nunca, pero el log lo enmascara por si
            // acaso: una red de seguridad, no una costumbre.
            _redactor.Add(known.Token);

            _logger.LogInformation(
                "El agente ya esta registrado (agente {AgentId}): se usa el token guardado.",
                known.AgentId);

            return known;
        }

        var secret = _options.RegistrationSecret?.Trim() ?? string.Empty;

        if (secret.Length == 0)
        {
            throw new AgentRegistrationException(
                "El agente no tiene token guardado y no hay secreto de registro en la configuracion. " +
                "Pida al administrador del servidor un secreto de registro " +
                "(`php artisan ops:print-agent-registration-secret <tienda>`), pongalo en " +
                "`RegistrationSecret` y vuelva a arrancar el agente.");
        }

        var request = new RegisterRequest(
            _options.Agent.Name.Trim(),
            _options.Server.StoreId,
            _options.Agent.InstanceId.Trim());

        _logger.LogInformation(
            "El agente se registra: instalacion {InstanceId} de la tienda {StoreId}.",
            request.InstanceId,
            request.StoreId);

        RegisterResponse response;

        try
        {
            response = await _api.RegisterAsync(request, secret, cancellationToken).ConfigureAwait(false);
        }
        catch (AgentApiException exception) when (!exception.IsTransient)
        {
            // EL RECHAZO: el servidor NO registro al agente, y el motivo es
            // suyo (la tienda no existe, el secreto no coincide, el canal
            // esta apagado). Un rechazo NO es un fallo pasajero: reintentar
            // es lo mismo que no hacer nada, y el agente se quedaria
            // esperando un token que no va a llegar.
            //
            // Y SE DICE CON EL MOTIVO Y CON LA TIENDA: la tienda es lo que no
            // se pudo resolver, y quien lo lea tiene que saber cual.
            throw new AgentRegistrationException(
                $"El servidor no registro al agente de la tienda {request.StoreId}: {exception.Message}. " +
                "No se reintenta: es una decision del servidor o un problema de configuracion.",
                exception);
        }

        if (string.IsNullOrWhiteSpace(response.Token))
        {
            throw new AgentRegistrationException(
                "El servidor registro al agente pero no entrego token: no se puede trabajar.");
        }

        var credentials = new AgentCredentials(
            response.AgentId,
            response.Token,
            string.IsNullOrWhiteSpace(response.InstanceId) ? request.InstanceId : response.InstanceId);

        _redactor.Add(credentials.Token);

        // El TOKEN se guarda cifrado (DPAPI). El secreto no: no se guarda.
        await _tokenStore.SaveAsync(credentials, cancellationToken).ConfigureAwait(false);

        var cleared = await _cleaner.ClearAsync(cancellationToken).ConfigureAwait(false);

        if (cleared)
        {
            _logger.LogWarning(
                "El secreto de registro se ha borrado de la configuracion: es de un solo uso.");
        }
        else
        {
            _logger.LogWarning(
                "El secreto de registro se ha usado: borrelo de `RegistrationSecret` en la configuracion.");
        }

        _logger.LogInformation(
            "El agente esta registrado (agente {AgentId}, instalacion {InstanceId}).",
            credentials.AgentId,
            credentials.InstanceId);

        return credentials;
    }
}
