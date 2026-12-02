using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.ServiceProcess;

namespace PosModerno.Agent.Service;

/// <summary>
/// Los COMANDOS del SERVICIO DE WINDOWS.
///
/// REGLA que fija esta clase: *el servicio es un servicio*: se registra,
/// arranca solo y sobrevive a un reinicio del PC. Un programa que hay que
/// lanzar a mano no es un servicio.
///
/// Y EL SERVICIO SE RECUPERA: si el agente se cae, el Windows lo vuelve a
/// arrancar. Una caja muda es una caja que no vende.
///
/// Y EN UN SISTEMA QUE NO ES WINDOWS NO HAY SERVICIO: los comandos lo dicen
/// con un motivo claro, en vez de reventar con el error de la biblioteca.
/// </summary>
public sealed class WindowsServiceCommands
{
    /// <summary>El nombre del servicio, tal y como lo dice el README.</summary>
    public const string ServiceName = "PosModernoAgente";

    /// <summary>El nombre que se ve en el administrador de servicios.</summary>
    public const string DisplayName = "POS Moderno - Agente LAN";

    private readonly string _serviceName;

    /// <summary>
    /// Crea los comandos del servicio de Windows.
    /// </summary>
    /// <param name="serviceName">
    /// El nombre del servicio. Por defecto, el del README; las pruebas usan
    /// uno de usar y tirar, para no tocar el servicio de la caja.
    /// </param>
    public WindowsServiceCommands(string serviceName = ServiceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        _serviceName = serviceName;
    }

    /// <summary>
    /// La FORMA del `binPath` que se pasa a `sc.exe`.
    ///
    /// REGLA que fija esta enumeracion: *el analizador de `sc.exe` no esta
    /// documentado*.
    ///
    /// Con un camino CON ESPACIOS, el valor del `binPath` se puede partir y
    /// `sc.exe` responde con su texto de uso (y no registra nada). Que forma
    /// acepte depende de la version de Windows, asi que el agente prueba las
    /// formas conocidas, en orden, y se queda con la primera que el gestor de
    /// servicios ACEPTE.
    ///
    /// Y DESPUES SE COMPRUEBA LO QUE QUEDO REGISTRADO (en `InstallAsync`):
    /// un servicio cuyo camino se registro sin comillas no arranca, porque
    /// Windows no encuentra el ejecutable en un camino con espacios.
    /// </summary>
    public enum BinPathForm
    {
        /// <summary>Las comillas del valor, sin escapar: `binPath= "C:\..."`.</summary>
        Bare = 0,

        /// <summary>Las comillas del valor, escapadas: `binPath= \"C:\...\"`.</summary>
        Escaped = 1,
    }

    /// <summary>
    /// Las formas que se prueban, en orden.
    /// </summary>
    private static readonly BinPathForm[] BinPathForms = [BinPathForm.Bare, BinPathForm.Escaped];

    /// <summary>
    /// Los argumentos con los que se registra el servicio.
    ///
    /// REGLA que fija este metodo: *arranque automatico*. Una caja se apaga y
    /// se enciende: el agente tiene que volver solo.
    ///
    /// Y LAS COMILLAS: el `DisplayName` NO las lleva escapadas (el analizador
    /// de `sc.exe` las quita, y el nombre se veria con comillas dentro). Del
    /// `binPath` hay dos formas, porque su analizador no esta documentado:
    /// ver `BinPathForm`.
    /// </summary>
    public static string BuildCreateArguments(string serviceName, string executablePath, string displayName) =>
        BuildCreateArguments(serviceName, executablePath, displayName, BinPathForm.Bare);

    /// <summary>
    /// Los argumentos del registro, en una forma concreta.
    /// </summary>
    public static string BuildCreateArguments(
        string serviceName,
        string executablePath,
        string displayName,
        BinPathForm form)
    {
        var quoted = form == BinPathForm.Escaped
            ? $"\\\"{executablePath}\\\""
            : $"\"{executablePath}\"";

        return $"create {serviceName} binPath= {quoted} start= auto DisplayName= \"{displayName}\"";
    }

    /// <summary>
    /// Instala el servicio de Windows.
    ///
    /// REGLA que fija este metodo: *una comprobacion honesta ANTES de llamar
    /// a `sc.exe`*.
    ///
    ///  1. El ejecutable tiene que existir en esa ruta. Si no existe, no se
    ///     registra el servicio: se registra un servicio que no arranca es
    ///     peor que no registrarlo.
    ///  2. Registrar un servicio de Windows exige una sesion con permisos de
    ///     administrador. Si no la hay, se dice: el agente **no se inventa**
    ///     ninguno ni pide que se le eleve nada.
    /// </summary>
    public async Task<ServiceCommandResult> InstallAsync(string executablePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        if (!OperatingSystem.IsWindows())
        {
            return NotWindows("El servicio de Windows solo se puede instalar en Windows.");
        }

        if (!File.Exists(executablePath))
        {
            return new ServiceCommandResult(
                false,
                $"No se instalo el servicio: el ejecutable no esta en '{executablePath}'.",
                1);
        }

        if (!IsAdministrator())
        {
            return new ServiceCommandResult(
                false,
                "No se instalo el servicio: registrar un servicio de Windows exige una sesion " +
                "con permisos de administrador. Vuelva a ejecutar el comando desde una consola " +
                "de administrador.",
                1);
        }

        var registered = false;
        var lastError = string.Empty;
        var lastExitCode = 1;

        // EL ANALIZADOR DE `sc.exe` NO ESTA DOCUMENTADO: se prueban las
        // formas conocidas, en orden, y se usa la primera que el gestor de
        // servicios ACEPTE. Con un camino con espacios, la forma equivocada
        // no da error: `sc.exe` responde con su texto de uso.
        foreach (var form in BinPathForms)
        {
            var created = await RunAsync(
                "sc.exe",
                BuildCreateArguments(_serviceName, executablePath, DisplayName, form),
                cancellationToken).ConfigureAwait(false);

            if (created.ExitCode == 0)
            {
                registered = true;
                break;
            }

            lastError = created.Output;
            lastExitCode = created.ExitCode;
        }

        if (!registered)
        {
            return new ServiceCommandResult(
                false,
                $"No se pudo instalar el servicio: {lastError}",
                lastExitCode);
        }

        // LO QUE QUEDO REGISTRADO: el `ImagePath` tiene que ser el ejecutable
        // que se pidio. Un camino con espacios registrado SIN comillas es un
        // servicio que no arranca, y es mejor enterarse aqui.
        var registered_ = await RunAsync("sc.exe", $"qc {_serviceName}", cancellationToken).ConfigureAwait(false);

        if (!registered_.Output.Contains(executablePath, StringComparison.OrdinalIgnoreCase))
        {
            await RunAsync("sc.exe", $"delete {_serviceName}", cancellationToken).ConfigureAwait(false);

            return new ServiceCommandResult(
                false,
                $"El servicio se registro con un camino que no es el esperado ('{executablePath}'). " +
                "Se ha eliminado: un servicio que no arranca es peor que no registrarlo.",
                1);
        }

        await RunAsync(
            "sc.exe",
            $"description {_serviceName} \"Agente LAN de impresion del POS Moderno\"",
            cancellationToken).ConfigureAwait(false);

        // Si el agente se cae, Windows lo vuelve a levantar: una caja muda es
        // una caja que no vende.
        await RunAsync(
            "sc.exe",
            $"failure {_serviceName} reset= 86400 actions= restart/5000/restart/10000/restart/30000",
            cancellationToken).ConfigureAwait(false);

        await RunAsync("sc.exe", $"failureflag {_serviceName} 1", cancellationToken).ConfigureAwait(false);

        return new ServiceCommandResult(
            true,
            $"El servicio '{_serviceName}' esta instalado y arranca solo.",
            0);
    }

    /// <summary>
    /// Elimina el servicio de Windows.
    /// </summary>
    public async Task<ServiceCommandResult> UninstallAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            return NotWindows("El servicio de Windows solo se puede quitar en Windows.");
        }

        var deleted = await RunAsync("sc.exe", $"delete {_serviceName}", cancellationToken).ConfigureAwait(false);

        return deleted.ExitCode == 0
            ? new ServiceCommandResult(true, $"El servicio '{_serviceName}' se ha quitado.", 0)
            : new ServiceCommandResult(false, $"No se pudo quitar el servicio: {deleted.Output}", deleted.ExitCode);
    }

    /// <summary>
    /// Arranca el servicio de Windows.
    /// </summary>
    public Task<ServiceCommandResult> StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(NotWindows("El servicio de Windows solo se puede arrancar en Windows."));
        }

        return Task.FromResult(StartWindows(_serviceName));
    }

    /// <summary>
    /// Para el servicio de Windows.
    /// </summary>
    public Task<ServiceCommandResult> StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(NotWindows("El servicio de Windows solo se puede parar en Windows."));
        }

        return Task.FromResult(StopWindows(_serviceName));
    }

    /// <summary>
    /// Pregunta por el estado del servicio de Windows.
    /// </summary>
    public Task<ServiceCommandResult> StatusAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(NotWindows("El servicio de Windows solo existe en Windows."));
        }

        return Task.FromResult(StatusWindows(_serviceName));
    }

    /// <summary>
    /// Arranca el servicio (Windows).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static ServiceCommandResult StartWindows(string serviceName)
    {
        try
        {
            using var controller = new ServiceController(serviceName);

            if (controller.Status != ServiceControllerStatus.Running)
            {
                controller.Start();
            }

            return new ServiceCommandResult(true, $"El servicio '{serviceName}' esta arrancado.", 0);
        }
        catch (Exception exception) when (exception is InvalidOperationException or SystemException)
        {
            return new ServiceCommandResult(false, $"No se pudo arrancar el servicio: {exception.Message}", 1);
        }
    }

    /// <summary>
    /// Para el servicio (Windows).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static ServiceCommandResult StopWindows(string serviceName)
    {
        try
        {
            using var controller = new ServiceController(serviceName);

            if (controller.Status == ServiceControllerStatus.Running)
            {
                controller.Stop();
            }

            return new ServiceCommandResult(true, $"El servicio '{serviceName}' esta parado.", 0);
        }
        catch (Exception exception) when (exception is InvalidOperationException or SystemException)
        {
            return new ServiceCommandResult(false, $"No se pudo parar el servicio: {exception.Message}", 1);
        }
    }

    /// <summary>
    /// El estado del servicio (Windows).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static ServiceCommandResult StatusWindows(string serviceName)
    {
        try
        {
            using var controller = new ServiceController(serviceName);

            var status = controller.Status;

            return new ServiceCommandResult(
                true,
                $"El servicio '{serviceName}' esta {Describe(status)}.",
                0);
        }
        catch (Exception exception) when (exception is InvalidOperationException or SystemException)
        {
            return new ServiceCommandResult(
                false,
                $"No se pudo leer el estado del servicio: {exception.Message}",
                1);
        }
    }

    private static ServiceCommandResult NotWindows(string message) =>
        new(false, message, 1);

    /// <summary>
    /// ¿La sesion actual tiene permisos de administrador?
    /// </summary>
    /// <remarks>
    /// Se pregunta, no se supone: el agente no inventa permisos ni eleva
    /// nada. Si la respuesta es que no, se lo dice al que lo lanzo.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);

            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (PlatformNotSupportedException)
        {
            // Sin soporte de cuentas de Windows: no se puede saber. Se dice
            // que no, que es la respuesta honesta.
            return false;
        }
    }

    /// <summary>
    /// El estado, en castellano.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static string Describe(ServiceControllerStatus status) => status switch
    {
        ServiceControllerStatus.Running => "en ejecucion",
        ServiceControllerStatus.Stopped => "parado",
        ServiceControllerStatus.StartPending => "arrancando",
        ServiceControllerStatus.StopPending => "parando",
        ServiceControllerStatus.Paused => "en pausa",
        ServiceControllerStatus.ContinuePending => "reanudando",
        _ => status.ToString(),
    };

    /// <summary>
    /// Ejecuta `sc.exe`.
    /// </summary>
    private static async Task<(int ExitCode, string Output)> RunAsync(
        string fileName,
        string arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"No se pudo ejecutar '{fileName}'.");

        var standard = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        var error = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        return (process.ExitCode, (standard + " " + error).Trim());
    }
}
