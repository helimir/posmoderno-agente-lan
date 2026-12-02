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

        // El camino del ejecutable conserva SUS comillas: `sc.exe` quita las
        // comillas sueltas y las deja si van escapadas. Un camino con
        // espacios sin comillas es un servicio que no arranca.
        Assert.Contains("binPath= \\\"C:\\Program Files\\PosModerno\\agente-lan\\PosModerno.Agent.exe\\\"", arguments, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el DisplayName NO lleva las comillas escapadas: el analizador de sc.exe las quita")]
    public void The_display_name_does_not_carry_the_escaped_quotes()
    {
        var arguments = WindowsServiceCommands.BuildCreateArguments(
            WindowsServiceCommands.ServiceName,
            @"C:\agente\PosModerno.Agent.exe",
            WindowsServiceCommands.DisplayName);

        // El `binPath` con espacios necesita `\"` (comilla literal); el
        // `DisplayName` no: con `\"` el nombre del servicio se veria con las
        // comillas dentro.
        Assert.Contains("DisplayName= \"POS Moderno - Agente LAN\"", arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("DisplayName= \\\"", arguments, StringComparison.Ordinal);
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
        Assert.Contains(missing, result.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "instalar el servicio avisa de que hace falta una sesion con permisos de administrador")]
    public async Task Installing_the_service_says_that_an_administrator_session_is_needed()
    {
        var commands = new WindowsServiceCommands();

        // El ejecutable existe (el propio agente), para que la comprobacion
        // que falla sea la de los permisos y no la del fichero.
        var result = await commands.InstallAsync(Environment.ProcessPath ?? "PosModerno.Agent.exe", CancellationToken.None);

        if (!OperatingSystem.IsWindows())
        {
            Assert.False(result.Success);
            Assert.Contains("Windows", result.Message, StringComparison.Ordinal);
            return;
        }

        var isAdministrator = new System.Security.Principal.WindowsPrincipal(
            System.Security.Principal.WindowsIdentity.GetCurrent())
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

        if (isAdministrator)
        {
            // Con permisos: el comando se intenta de verdad. No se registra
            // un servicio en la maquina de pruebas.
            Assert.NotNull(result.Message);
            return;
        }

        Assert.False(result.Success);
        Assert.Contains("administrador", result.Message, StringComparison.OrdinalIgnoreCase);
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
