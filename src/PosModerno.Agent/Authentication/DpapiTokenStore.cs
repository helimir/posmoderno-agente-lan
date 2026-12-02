using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;

namespace PosModerno.Agent.Authentication;

/// <summary>
/// El token en reposo, cifrado con DPAPI.
///
/// REGLA que fija esta clase: *en el disco, en claro, no*.
///
/// DPAPI (Data Protection API) cifra la credencial con una clave que el
/// SISTEMA protege: por usuario (`CurrentUser`) o por maquina
/// (`LocalMachine`). Sin esa clave, el fichero no se puede descifrar ni
/// desde otro usuario ni desde otra maquina.
///
/// Y FUERA DE WINDOWS NO HAY DPAPI: la clase se niega a funcionar, en vez
/// de escribir el token en claro. Un almacen que "funciona" en Linux
/// escribiendo el token en plano seria un fallo de seguridad disfrazado de
/// portabilidad.
/// </summary>
public sealed class DpapiTokenStore : ITokenStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _path;
    private readonly TokenProtectionScope _scope;

    /// <summary>
    /// Crea el almacen sobre el fichero indicado.
    /// </summary>
    /// <param name="path">El fichero cifrado.</param>
    /// <param name="scope">El ambito de DPAPI.</param>
    /// <exception cref="PlatformNotSupportedException">
    /// El sistema no es Windows: sin DPAPI el token no se puede proteger.
    /// </exception>
    public DpapiTokenStore(string path, TokenProtectionScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Sin DPAPI NO HAY ALMACEN: se falla aqui, en el arranque, y no a
        // mitad de una venta. Un almacen que "funciona" en Linux
        // escribiendo el token en claro seria un fallo de seguridad
        // disfrazado de portabilidad.
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(
                "El token en reposo se protege con DPAPI, que solo existe en Windows. " +
                "Este agente es un servicio de Windows: en otro sistema no se guarda el token.");
        }

        _path = path;
        _scope = scope;
    }

    /// <inheritdoc />
    public Task<AgentCredentials?> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (OperatingSystem.IsWindows())
        {
            if (!File.Exists(_path))
            {
                return Task.FromResult<AgentCredentials?>(null);
            }

            var encrypted = File.ReadAllBytes(_path);
            var plain = Unprotect(encrypted, _scope);

            var stored = JsonSerializer.Deserialize<StoredCredentials>(plain, JsonOptions);

            if (stored is null)
            {
                return Task.FromResult<AgentCredentials?>(null);
            }

            return Task.FromResult<AgentCredentials?>(
                new AgentCredentials(stored.AgentId, stored.Token, stored.InstanceId));
        }

        throw new PlatformNotSupportedException(
            "El token en reposo se protege con DPAPI, que solo existe en Windows. " +
            "Este agente es un servicio de Windows: en otro sistema no se guarda el token.");
    }

    /// <inheritdoc />
    public Task SaveAsync(AgentCredentials credentials, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        cancellationToken.ThrowIfCancellationRequested();

        if (OperatingSystem.IsWindows())
        {
            var stored = new StoredCredentials(credentials.AgentId, credentials.Token, credentials.InstanceId);
            var plain = JsonSerializer.SerializeToUtf8Bytes(stored, JsonOptions);
            var encrypted = Protect(plain, _scope);

            var directory = Path.GetDirectoryName(_path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // La escritura es ATOMICA: se escribe a un fichero temporal y se
            // mueve. Un corte de luz a mitad no deja un token a medias.
            var temporary = _path + ".tmp";

            File.WriteAllBytes(temporary, encrypted);
            File.Move(temporary, _path, overwrite: true);

            return Task.CompletedTask;
        }

        throw new PlatformNotSupportedException(
            "El token en reposo se protege con DPAPI, que solo existe en Windows. " +
            "Este agente es un servicio de Windows: en otro sistema no se guarda el token.");
    }

    /// <inheritdoc />
    public Task ClearAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (File.Exists(_path))
        {
            File.Delete(_path);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Cifra con la clave de Windows.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static byte[] Protect(byte[] plain, TokenProtectionScope scope) =>
        ProtectedData.Protect(plain, optionalEntropy: null, BclScope(scope));

    /// <summary>
    /// Descifra con la clave de Windows.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static byte[] Unprotect(byte[] encrypted, TokenProtectionScope scope) =>
        ProtectedData.Unprotect(encrypted, optionalEntropy: null, BclScope(scope));

    /// <summary>
    /// Traduce el ambito del agente al ambito de la biblioteca.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static DataProtectionScope BclScope(TokenProtectionScope scope) => scope switch
    {
        TokenProtectionScope.CurrentUser => DataProtectionScope.CurrentUser,
        _ => DataProtectionScope.LocalMachine,
    };

    /// <summary>
    /// La credencial tal y como se serializa antes de cifrar.
    /// </summary>
    private sealed record StoredCredentials(int AgentId, string Token, string InstanceId);
}
