using Microsoft.Extensions.Logging;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Registration;

/// <summary>
/// La ROTACION del token.
///
/// REGLA que fija esta clase: *el token nuevo se guarda en el almacen*.
///
/// El token anterior sigue valiendo un rato (la ventana de gracia del
/// servidor), para que el token nuevo llegue sin dejar la caja muda. Cuando
/// llega, el agente lo guarda cifrado y sigue con el.
///
/// Y EL TOKEN NUEVO SOLO SE VE UNA VEZ: si el agente no lo guardara, habria
/// que volver a registrarlo, y el registro es un reinstalado que mata el
/// token anterior.
/// </summary>
public sealed class AgentTokenRotator
{
    private readonly ITokenStore _tokenStore;
    private readonly IPrintAgentApiClient _api;
    private readonly ILogger<AgentTokenRotator> _logger;

    /// <summary>
    /// Crea el rotador de token.
    /// </summary>
    public AgentTokenRotator(
        ITokenStore tokenStore,
        IPrintAgentApiClient api,
        ILogger<AgentTokenRotator> logger)
    {
        _tokenStore = tokenStore ?? throw new ArgumentNullException(nameof(tokenStore));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// Rota el token y guarda el nuevo.
    /// </summary>
    /// <returns>El token nuevo, para que el operador lo vea si hace falta.</returns>
    /// <exception cref="AgentRegistrationException">El agente no esta registrado.</exception>
    public async Task<string> RotateAsync(CancellationToken cancellationToken)
    {
        var current = await _tokenStore.LoadAsync(cancellationToken).ConfigureAwait(false);

        if (current is null)
        {
            throw new AgentRegistrationException(
                "El agente no tiene token guardado: no hay nada que rotar. " +
                "Registre el agente con un secreto de registro.");
        }

        var response = await _api.RotateAsync(current, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(response.Token))
        {
            throw new AgentRegistrationException("El servidor no entrego un token nuevo: no se puede rotar.");
        }

        var rotated = new AgentCredentials(response.AgentId, response.Token, current.InstanceId);

        await _tokenStore.SaveAsync(rotated, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "El token del agente {AgentId} se ha rotado. El anterior vale hasta {ValidUntil}.",
            rotated.AgentId,
            response.TokenValidUntil);

        return rotated.Token;
    }
}
