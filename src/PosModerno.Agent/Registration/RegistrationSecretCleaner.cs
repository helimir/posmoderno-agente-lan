using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace PosModerno.Agent.Registration;

/// <summary>
/// El limpiador del secreto de registro.
///
/// REGLA que fija esta clase: *el secreto no se queda en la configuracion*.
///
/// El secreto se entrega en la configuracion (es la unica forma de que el
/// instalador lo ponga) y es de UN SOLO USO: el servidor lo rota en cada
/// emision. Despues de usarlo, el agente lo borra de donde estaba.
///
/// Y NO ES CRITICO QUE SE BORRE: si el fichero esta en solo lectura (una
/// instalacion en `Program Files`), el agente lo dice y sigue: el servidor
/// ya lo ha rotado, y el secreto en claro no sirve para nada.
/// </summary>
public sealed class RegistrationSecretCleaner : IRegistrationSecretCleaner
{
    private const string SecretKey = "RegistrationSecret";

    private readonly string _path;
    private readonly ILogger<RegistrationSecretCleaner> _logger;

    /// <summary>
    /// Crea el limpiador sobre el fichero de configuracion.
    /// </summary>
    public RegistrationSecretCleaner(string path, ILogger<RegistrationSecretCleaner> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<bool> ClearAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
        {
            return false;
        }

        try
        {
            var content = await File.ReadAllTextAsync(_path, cancellationToken).ConfigureAwait(false);

            JsonNode? root = JsonNode.Parse(content);

            if (root is not JsonObject configuration ||
                !configuration.ContainsKey(SecretKey))
            {
                return false;
            }

            configuration[SecretKey] = string.Empty;

            var temporary = _path + ".tmp";

            await File.WriteAllTextAsync(
                temporary,
                root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                cancellationToken).ConfigureAwait(false);

            File.Move(temporary, _path, overwrite: true);

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(
                exception,
                "No se pudo borrar el secreto de registro de {Path}: {Message}. Borrelo a mano.",
                _path,
                exception.Message);

            return false;
        }
    }
}
