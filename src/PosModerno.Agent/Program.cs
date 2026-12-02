using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PosModerno.Agent.Agent;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Logging;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Service;

namespace PosModerno.Agent;

/// <summary>
/// El ENTRADA del agente.
///
/// REGLA que fija esta clase: *un binario, dos modos*.
///
/// El mismo ejecutable se instala como servicio de Windows y se ejecuta en
/// consola (`--console`) para que el tecnico del cliente pueda depurar.
/// Los comandos de servicio y el de rotacion del token estan en el mismo
/// binario.
///
/// Y LA VALIDACION DE CERTIFICADOS NO SE DESACTIVA: en ningun modo, ni en
/// pruebas, ni "para depurar".
///
/// Y EL `http://` SOLO SE ADMITE HACIA EL LOOPBACK, Y SOLO EN DESARROLLO: la
/// excepcion del canal, con sus tres ramas, esta en
/// `Configuration/ServerEndpointPolicy.cs`.
/// </summary>
public static class Program
{
    /// <summary>
    /// El punto de entrada.
    /// </summary>
    public static async Task<int> Main(string[] args)
    {
        AgentCommand command;

        try
        {
            command = AgentCommandLine.Parse(args);
        }
        catch (AgentCommandLineException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }

        if (command == AgentCommand.Help)
        {
            Console.WriteLine(AgentCommandLine.Usage);
            return 0;
        }

        if (command is AgentCommand.Install or AgentCommand.Uninstall or AgentCommand.Start or AgentCommand.Stop or AgentCommand.Status)
        {
            return await RunServiceCommandAsync(command).ConfigureAwait(false);
        }

        return await RunAgentAsync(command).ConfigureAwait(false);
    }

    /// <summary>
    /// Los comandos del servicio de Windows.
    /// </summary>
    private static async Task<int> RunServiceCommandAsync(AgentCommand command)
    {
        var commands = new WindowsServiceCommands();

        var result = command switch
        {
            AgentCommand.Install => await commands
                .InstallAsync(Environment.ProcessPath ?? "PosModerno.Agent.exe", CancellationToken.None)
                .ConfigureAwait(false),
            AgentCommand.Uninstall => await commands.UninstallAsync(CancellationToken.None).ConfigureAwait(false),
            AgentCommand.Start => await commands.StartAsync(CancellationToken.None).ConfigureAwait(false),
            AgentCommand.Stop => await commands.StopAsync(CancellationToken.None).ConfigureAwait(false),
            _ => await commands.StatusAsync(CancellationToken.None).ConfigureAwait(false),
        };

        Console.WriteLine(result.Message);

        return result.Success ? 0 : 1;
    }

    /// <summary>
    /// El agente: en consola, o como servicio de Windows.
    /// </summary>
    private static async Task<int> RunAgentAsync(AgentCommand command)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            // El contenido (la configuracion) esta al lado del ejecutable:
            // un servicio de Windows arranca con el directorio del sistema
            // como directorio de trabajo, y ahi no esta el `appsettings.json`.
            Args = [],
            ContentRootPath = AppContext.BaseDirectory,
        });

        var options = builder.Configuration.Get<AgentOptions>() ?? new AgentOptions();

        // EL ENTORNO DEL PROCESO: es lo que decide, por defecto, si el
        // `http://` hacia el loopback se admite (en `Development`, si; en
        // cualquier otro, no). Lo dice el despliegue, no el codigo.
        var environmentName = builder.Environment.EnvironmentName;

        try
        {
            AgentConfigurationValidator.ValidateOrThrow(options, environmentName);
        }
        catch (AgentConfigurationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }

        var redactor = new SecretRedactor();
        redactor.Add(options.RegistrationSecret);

        var dataDirectory = AgentServiceCollectionExtensions.ResolveDataDirectory(options);

        builder.Logging.ClearProviders();

        builder.Logging.AddProvider(new RotatingFileLoggerProvider(
            Path.Combine(dataDirectory, "agente.log"),
            options.Logging.MaxFileSizeBytes,
            options.Logging.MinimumLevel,
            redactor));

        if (command == AgentCommand.Console)
        {
            // En consola tambien se ve el log en pantalla: el tecnico
            // depura mirando.
            builder.Logging.AddConsole();
        }

        // El cliente HTTP no escribe las cabeceras: el token viaja en una de
        // ellas.
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

        builder.Services.AddPrintAgent(builder.Configuration, redactor, environmentName);

        // `AddWindowsService` no hace nada fuera de Windows, y dentro solo
        // si el proceso lo arranco el administrador de servicios. Tiene que
        // registrarse ANTES de construir el contenedor: despues ya no hay
        // nada que registrar.
        builder.Services.AddWindowsService();

        using var host = builder.Build();

        // EL AVISO DE ARRANQUE: si el canal va en claro (la excepcion del
        // loopback), se dice en el log, con el host. Ahora que hay log, y no
        // antes: un aviso que no llega al log no es un aviso.
        host.Services.GetRequiredService<StartupNotifier>().Report(options, environmentName);

        if (command == AgentCommand.Rotate)
        {
            return await RotateAsync(host.Services).ConfigureAwait(false);
        }

        await host.RunAsync().ConfigureAwait(false);

        return 0;
    }

    /// <summary>
    /// La rotacion del token, a mano.
    /// </summary>
    private static async Task<int> RotateAsync(IServiceProvider services)
    {
        var rotator = services.GetRequiredService<AgentTokenRotator>();

        try
        {
            await rotator.RotateAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (AgentRegistrationException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 4;
        }

        Console.WriteLine("El token del agente se ha rotado y guardado.");

        return 0;
    }
}
