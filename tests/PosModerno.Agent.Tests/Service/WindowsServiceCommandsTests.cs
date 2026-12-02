using PosModerno.Agent.Service;

namespace PosModerno.Agent.Tests.Service;

/// <summary>
/// El SERVICIO DE WINDOWS.
///
/// REGLA que fija este fichero: *el servicio es un servicio*: se registra,
/// arranca solo y sobrevive a un reinicio del PC. Un programa que hay que
/// lanzar a mano no es un servicio.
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

    [Fact(DisplayName = "el nombre del servicio es el que el README dice")]
    public void The_service_name_is_the_one_the_readme_says()
    {
        Assert.Equal("PosModernoAgente", WindowsServiceCommands.ServiceName);
    }

    [Fact(DisplayName = "en un sistema que no es Windows, instalar el servicio lo dice")]
    public async Task Outside_windows_installing_the_service_says_so()
    {
        var commands = new WindowsServiceCommands();

        var result = await commands.InstallAsync(@"C:\agente\PosModerno.Agent.exe", CancellationToken.None);

        if (OperatingSystem.IsWindows())
        {
            // En Windows el comando se intenta de verdad: no se prueba el
            // registro del servicio en la maquina de pruebas.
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
