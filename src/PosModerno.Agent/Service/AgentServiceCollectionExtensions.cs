using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PosModerno.Agent.Agent;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Journal;
using PosModerno.Agent.Logging;
using PosModerno.Agent.Printing;
using PosModerno.Agent.Registration;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Service;

/// <summary>
/// La COMPOSICION del agente.
///
/// REGLA que fija esta clase: *el nucleo es portable y el servicio es de
/// Windows*.
///
/// Aqui se conectan las piezas: la configuracion, el almacen del token
/// (DPAPI), el journal, los escritores, el cliente HTTP y el bucle.
///
/// Y NINGUN SECRETO EN EL CODIGO: aqui no hay ningun token, ningun secreto
/// de registro y ningun certificado.
/// </summary>
public static class AgentServiceCollectionExtensions
{
    /// <summary>
    /// Registra todo lo que el agente necesita.
    /// </summary>
    /// <param name="services">Los servicios.</param>
    /// <param name="configuration">La configuracion (raiz).</param>
    /// <param name="redactor">El ocultador de secretos del log.</param>
    /// <param name="environmentName">
    /// El entorno del proceso: es lo que decide, por defecto, si el `http://`
    /// hacia el loopback se admite.
    /// </param>
    public static IServiceCollection AddPrintAgent(
        this IServiceCollection services,
        IConfiguration configuration,
        SecretRedactor redactor,
        string? environmentName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(redactor);

        var options = configuration.Get<AgentOptions>() ?? new AgentOptions();

        AgentConfigurationValidator.ValidateOrThrow(options, environmentName);

        var dataDirectory = ResolveDataDirectory(options);

        services.AddSingleton(options);
        services.AddSingleton<IOptions<AgentOptions>>(Options.Create(options));
        services.AddSingleton(redactor);

        // EL AVISO DE ARRANQUE: lo dice el log, si el canal va en claro.
        services.AddSingleton<StartupNotifier>();

        // EL TOKEN EN REPOSO: cifrado con DPAPI, en el disco nunca en claro.
        services.AddSingleton<ITokenStore>(_ => new DpapiTokenStore(
            ResolveTokenPath(options, dataDirectory),
            ResolveScope(options)));

        // EL JOURNAL: lo que hace "efectivamente una vez".
        services.AddSingleton<IJournalStore>(_ => new JsonlJournalStore(
            Path.Combine(dataDirectory, "journal.jsonl")));

        // LOS ESCRITORES: la configuracion elige el transporte.
        services.AddSingleton<IPrinterWriterResolver>(_ => new PrinterWriterFactory(options.Printers));

        // EL CLIENTE: la validacion de certificados no se desactiva nunca.
        services.AddSingleton<IPrintAgentApiClient>(_ => new PrintAgentApiClient(
            PrintAgentHttpClientFactory.Create(new Uri(options.Server.BaseUrl))));

        // EL REGISTRO: el secreto de una vez, que no se guarda en ningun sitio.
        services.AddSingleton<IRegistrationSecretCleaner>(provider => new RegistrationSecretCleaner(
            ResolveConfigurationPath(),
            provider.GetRequiredService<ILogger<RegistrationSecretCleaner>>()));

        services.AddSingleton<IAgentRegistrationService, AgentRegistrationService>();
        services.AddSingleton<AgentTokenRotator>();
        services.AddSingleton<JobProcessor>();
        services.AddSingleton<IAsyncDelay, SystemAsyncDelay>();
        services.AddSingleton<PrintAgentRunner>();
        services.AddHostedService<PrintAgentWorker>();

        return services;
    }

    /// <summary>
    /// El directorio de datos: el del sistema en Windows, y uno local fuera.
    /// </summary>
    public static string ResolveDataDirectory(AgentOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.DataDirectory))
        {
            return options.DataDirectory.Trim();
        }

        if (!string.IsNullOrWhiteSpace(options.Logging.Directory))
        {
            return options.Logging.Directory.Trim();
        }

        return OperatingSystem.IsWindows()
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "PosModerno",
                "agente-lan")
            : Path.Combine(AppContext.BaseDirectory, "data");
    }

    /// <summary>
    /// El fichero del token en reposo.
    /// </summary>
    public static string ResolveTokenPath(AgentOptions options, string dataDirectory)
    {
        if (!string.IsNullOrWhiteSpace(options.TokenStore.Path))
        {
            return options.TokenStore.Path.Trim();
        }

        return Path.Combine(dataDirectory, "token.dat");
    }

    /// <summary>
    /// El ambito de DPAPI.
    /// </summary>
    public static TokenProtectionScope ResolveScope(AgentOptions options) =>
        string.Equals(options.TokenStore.Scope?.Trim(), "CurrentUser", StringComparison.OrdinalIgnoreCase)
            ? TokenProtectionScope.CurrentUser
            : TokenProtectionScope.LocalMachine;

    /// <summary>
    /// El fichero de configuracion: el que esta al lado del ejecutable.
    /// </summary>
    public static string ResolveConfigurationPath() =>
        Path.Combine(AppContext.BaseDirectory, "appsettings.json");
}
