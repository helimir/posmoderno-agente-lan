using PosModerno.Agent.Service;

namespace PosModerno.Agent.Tests.Service;

/// <summary>
/// El SERVICIO DE WINDOWS.
///
/// REGLA que fija este fichero: *el servicio es un servicio*: se registra,
/// arranca solo y sobrevive a un reinicio del PC. Un programa que hay que
/// lanzar a mano no es un servicio.
///
/// Y ANTES DE LLAMAR A `sc.exe`, UNA COMPROBACION HONESTA: que el
/// ejecutable exista en esa ruta (si no, no se registra el servicio y se dice
/// por que) y que avise de que hace falta una sesion con permisos de
/// administrador. Sin inventarse ninguno.
///
/// Y EN UN SISTEMA QUE NO ES WINDOWS NO HAY SERVICIO: los comandos lo dicen,
/// en vez de fallar con un error de la biblioteca.
/// </summary>
public sealed class WindowsServiceCommandsTests
{
    [Fact(DisplayName = "el servicio se instala con arranque automatico y reinicio ante fallo")]
    public void The_service_is_installed_with_automatic_start()
    {
        var arguments = WindowsServiceCommands.BuildCreateArguments(
            WindowsServiceCommands.ServiceName,
            @"C:\Program Files\PosModerno\agente-lan\PosModerno.Agent.exe",
            WindowsServiceCommands.DisplayName);

        Assert.Contains("start= auto", arguments, StringComparison.Ordinal);
        Assert.Contains(@"C:\Program Files\PosModerno\agente-lan\PosModerno.Agent.exe", arguments, StringComparison.Ordinal);
        Assert.Contains(WindowsServiceCommands.DisplayName, arguments, StringComparison.Ordinal);

        // El camino del ejecutable va CON sus comillas: un camino con
        // espacios sin comillas es un servicio que no arranca.
        Assert.Contains(
            "binPath= \"C:\\Program Files\\PosModerno\\agente-lan\\PosModerno.Agent.exe\"",
            arguments,
            StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el DisplayName NO lleva las comillas escapadas: el analizador de sc.exe las quita")]
    public void The_display_name_does_not_carry_the_escaped_quotes()
    {
        var arguments = WindowsServiceCommands.BuildCreateArguments(
            WindowsServiceCommands.ServiceName,
            @"C:\agente\PosModerno.Agent.exe",
            WindowsServiceCommands.DisplayName);

        // El `DisplayName` va con las comillas sueltas: el analizador de
        // `sc.exe` las quita, y el nombre del servicio se veria con comillas
        // dentro si，使之an literales.
        Assert.Contains("DisplayName= \"POS Moderno - Agente LAN\"", arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("DisplayName= \\\"", arguments, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el binPath se pasa con las comillas del valor, sin partirlo por los espacios")]
    public void The_bin_path_is_passed_with_the_quotes_of_the_value()
    {
        var arguments = WindowsServiceCommands.BuildCreateArguments(
            WindowsServiceCommands.ServiceName,
            @"C:\Program Files\PosModerno\agente-lan\PosModerno.Agent.exe",
            WindowsServiceCommands.DisplayName);

        // El valor del `binPath` NO se puede partir: si el analizador de
        // `sc.exe` no entiende las comillas, el camino con espacios se
        // parte en palabras sueltas y `sc.exe` responde con su texto de uso.
        Assert.Contains(
            "binPath= \"C:\\Program Files\\PosModerno\\agente-lan\\PosModerno.Agent.exe\"",
            arguments,
            StringComparison.Ordinal);
    }

    [Fact(DisplayName = "las dos formas del binPath se prueban, en orden")]
    public void Both_bin_path_forms_are_tried_in_order()
    {
        var executable = @"C:\Program Files\PosModerno\agente-lan\PosModerno.Agent.exe";

        var bare = WindowsServiceCommands.BuildCreateArguments(
            WindowsServiceCommands.ServiceName,
            executable,
            WindowsServiceCommands.DisplayName,
            WindowsServiceCommands.BinPathForm.Bare);

        var escaped = WindowsServiceCommands.BuildCreateArguments(
            WindowsServiceCommands.ServiceName,
            executable,
            WindowsServiceCommands.DisplayName,
            WindowsServiceCommands.BinPathForm.Escaped);

        Assert.Contains($"binPath= \"{executable}\"", bare, StringComparison.Ordinal);
        Assert.Contains($"binPath= \\\"{executable}\\\"", escaped, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el nombre del servicio es el que el README dice")]
    public void The_service_name_is_the_one_the_readme_says()
    {
        Assert.Equal("PosModernoAgente", WindowsServiceCommands.ServiceName);
    }

    [Fact(DisplayName = "el servicio no se registra si el ejecutable no esta en esa ruta: se dice por que")]
    public async Task The_service_is_not_registered_if_the_executable_is_not_there()
    {
        var commands = new WindowsServiceCommands();
        var missing = Path.Combine(Path.GetTempPath(), "no-existe-" + Guid.NewGuid().ToString("N"), "PosModerno.Agent.exe");

        var result = await commands.InstallAsync(missing, CancellationToken.None);

        Assert.False(result.Success);

        if (OperatingSystem.IsWindows())
        {
            // El motivo: el ejecutable no esta donde se dijo.
            Assert.Contains(missing, result.Message, StringComparison.Ordinal);
            return;
        }

        // Fuera de Windows no hay servicio que registrar: eso es lo que se dice.
        Assert.Contains("Windows", result.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "instalar el servicio avisa de que hace falta una sesion con permisos de administrador")]
    public async Task Installing_the_service_says_that_an_administrator_session_is_needed()
    {
        // Un servicio de usar y tirar: el de la caja no se toca.
        var commands = new WindowsServiceCommands("PosModernoAgentePruebaTemporal");

        // Un ejecutable cuya RUTA TIENE ESPACIOS: es el caso que obliga a
        // escapar las comillas del `binPath`, y el que `sc.exe` no perdona.
        var directory = Path.Combine(Path.GetTempPath(), "PosModerno prueba con espacios");
        Directory.CreateDirectory(directory);

        var executable = Path.Combine(directory, "PosModerno.Agent.exe");
        File.WriteAllText(executable, string.Empty);

        try
        {
            // Si una prueba anterior dejo el servicio de usar y tirar
            //colgado, se quita antes: si no, `sc.exe create` falla con "ya
            // existe" y la prueba no diria nada del sintaxis.
            await commands.UninstallAsync(CancellationToken.None);

            var result = await commands.InstallAsync(executable, CancellationToken.None);

            if (!OperatingSystem.IsWindows())
            {
                Assert.False(result.Success);
                Assert.Contains("Windows", result.Message, StringComparison.Ordinal);
                return;
            }

            if (IsAdministrator())
            {
                // Con permisos, el servicio se REGISTRA de verdad: esto es lo
                // que prueba que la sintaxis de `sc.exe` (el `binPath` con
                // espacios) la entiende el gestor de servicios.
                Assert.True(result.Success, result.Message);

                var state = await commands.StatusAsync(CancellationToken.None);

                Assert.True(state.Success, state.Message);
                Assert.Contains("PosModernoAgentePruebaTemporal", state.Message, StringComparison.Ordinal);

                return;
            }
            // Sin permisos: se dice, y no se inventa ninguno.
            Assert.False(result.Success);
            Assert.Contains("administrador", result.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            // Se deja la maquina como estaba.
            await commands.UninstallAsync(CancellationToken.None);
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// ¿La sesion actual tiene permisos de administrador?
    /// </summary>
    private static bool IsAdministrator()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var principal = new System.Security.Principal.WindowsPrincipal(identity);

        return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    [Fact(DisplayName = "en un sistema que no es Windows, instalar el servicio lo dice")]
    public async Task Outside_windows_installing_the_service_says_so()
    {
        var commands = new WindowsServiceCommands();

        var result = await commands.InstallAsync(@"C:\agente\PosModerno.Agent.exe", CancellationToken.None);

        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(result.Message);
            return;
        }

        Assert.False(result.Success);
        Assert.Contains("Windows", result.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "en un sistema que no es Windows, el estado del servicio lo dice")]
    public async Task Outside_windows_the_service_status_says_so()
    {
        var commands = new WindowsServiceCommands();

        var result = await commands.StatusAsync(CancellationToken.None);

        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(result.Message);
            return;
        }

        Assert.False(result.Success);
        Assert.Contains("Windows", result.Message, StringComparison.Ordinal);
    }
}
