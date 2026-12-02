using PosModerno.Agent.Authentication;

namespace PosModerno.Agent.Tests.Authentication;

/// <summary>
/// El TOKEN EN REPOSO.
///
/// REGLA que fija este fichero: *el token en reposo se protege con DPAPI y en
/// el disco, en claro, no*.
///
/// El token es la credencial de UNA caja: el radio de impacto de una fuga es
/// una terminal. Un token en claro en el disco es un token que un volcado
/// de disco, una copia de seguridad o un ticket de soporte se llevan por
/// delante.
///
/// Y FUERA DE WINDOWS NO HAY DPAPI: el almacen se niega a funcionar en
/// silencio, en vez de escribir el token en claro.
/// </summary>
public sealed class DpapiTokenStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el token en reposo se guarda cifrado con DPAPI y no en claro en el disco")]
    public async Task The_token_is_stored_encrypted_and_never_in_clear()
    {
        var path = Path.Combine(_directory, "token.dat");

        if (OperatingSystem.IsWindows())
        {
            var store = new DpapiTokenStore(path, TokenProtectionScope.LocalMachine);
            var credentials = new AgentCredentials(42, "el-token-en-claro", "caja-01");

            await store.SaveAsync(credentials, CancellationToken.None);

            var raw = File.ReadAllText(path);

            Assert.DoesNotContain("el-token-en-claro", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("caja-01", raw, StringComparison.Ordinal);

            var loaded = await store.LoadAsync(CancellationToken.None);

            Assert.NotNull(loaded);
            Assert.Equal(42, loaded.AgentId);
            Assert.Equal("el-token-en-claro", loaded.Token);
            Assert.Equal("caja-01", loaded.InstanceId);
            return;
        }

        // Sin DPAPI no hay DPAPI: el almacen no cae a escribir en claro.
        Assert.Throws<PlatformNotSupportedException>(
            () => new DpapiTokenStore(path, TokenProtectionScope.LocalMachine));
    }

    [Fact(DisplayName = "sin token guardado, el almacen devuelve que no hay ninguno")]
    public async Task Without_a_stored_token_the_store_says_there_is_none()
    {
        var path = Path.Combine(_directory, "token.dat");

        if (OperatingSystem.IsWindows())
        {
            var store = new DpapiTokenStore(path, TokenProtectionScope.CurrentUser);

            Assert.Null(await store.LoadAsync(CancellationToken.None));
            return;
        }

        Assert.Throws<PlatformNotSupportedException>(
            () => new DpapiTokenStore(path, TokenProtectionScope.CurrentUser));
    }

    [Fact(DisplayName = "el token se puede borrar del disco: el agente se queda sin credencial")]
    public async Task The_token_can_be_cleared_from_the_disk()
    {
        var path = Path.Combine(_directory, "token.dat");

        if (OperatingSystem.IsWindows())
        {
            var store = new DpapiTokenStore(path, TokenProtectionScope.LocalMachine);
            await store.SaveAsync(new AgentCredentials(1, "token", "caja"), CancellationToken.None);

            await store.ClearAsync(CancellationToken.None);

            Assert.False(File.Exists(path));
            Assert.Null(await store.LoadAsync(CancellationToken.None));
            return;
        }

        Assert.Throws<PlatformNotSupportedException>(
            () => new DpapiTokenStore(path, TokenProtectionScope.LocalMachine));
    }
}
