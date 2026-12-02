using System.Text.Json.Nodes;
using PosModerno.Agent.Configuration;

namespace PosModerno.Agent.Tests.Configuration;

/// <summary>
/// El EJEMPLO DE CONFIGURACION.
///
/// REGLA que fija este fichero: *el ejemplo de configuracion tiene la forma
/// que dice el README*.
///
/// El README es lo que lee el tecnico del cliente: si el ejemplo se separa
/// del README, el instalador se equivoca. Este test es el que ata las dos
/// cosas.
///
/// Y EL EJEMPLO NO TIENE SECRETOS: la clave de registro va vacia, porque el
/// secreto lo emite el administrador del servidor, en mano.
/// </summary>
public sealed class ExampleConfigurationTests
{
    [Fact(DisplayName = "el ejemplo de configuracion tiene la forma que dice el README")]
    public void The_example_configuration_has_the_shape_the_readme_says()
    {
        var configuration = JsonNode.Parse(File.ReadAllText(ExamplePath())) as JsonObject;

        Assert.NotNull(configuration);

        var server = configuration["Server"] as JsonObject;
        Assert.NotNull(server);
        Assert.Equal("https://pos.ejemplo.com", server["BaseUrl"]!.GetValue<string>());
        Assert.Equal(1, server["StoreId"]!.GetValue<int>());

        var agent = configuration["Agent"] as JsonObject;
        Assert.NotNull(agent);
        Assert.Equal("Caja del mostrador", agent["Name"]!.GetValue<string>());
        Assert.Equal("caja-01", agent["InstanceId"]!.GetValue<string>());
        Assert.Equal(25, agent["PollingSeconds"]!.GetValue<int>());

        var printers = configuration["Printers"] as JsonArray;
        Assert.NotNull(printers);
        var printer = printers[0] as JsonObject;
        Assert.NotNull(printer);
        Assert.Equal("TERM-01", printer["Key"]!.GetValue<string>());
        Assert.Equal("Termica mostrador", printer["Name"]!.GetValue<string>());
        Assert.Equal("tcp", printer["Transport"]!.GetValue<string>());
        Assert.Equal("192.168.1.50", printer["Host"]!.GetValue<string>());
        Assert.Equal(9100, printer["Port"]!.GetValue<int>());
    }

    [Fact(DisplayName = "el ejemplo de configuracion no lleva ningun secreto")]
    public void The_example_configuration_carries_no_secret()
    {
        var configuration = JsonNode.Parse(File.ReadAllText(ExamplePath())) as JsonObject;

        Assert.NotNull(configuration);
        Assert.Equal(string.Empty, configuration["RegistrationSecret"]!.GetValue<string>());
    }

    [Fact(DisplayName = "el ejemplo de configuracion es valido")]
    public void The_example_configuration_is_valid()
    {
        var configuration = JsonNode.Parse(File.ReadAllText(ExamplePath()));

        var options = new AgentOptions
        {
            Server = new ServerOptions
            {
                BaseUrl = configuration!["Server"]!["BaseUrl"]!.GetValue<string>(),
                StoreId = configuration["Server"]!["StoreId"]!.GetValue<int>(),
            },
            Agent = new AgentIdentityOptions
            {
                Name = configuration["Agent"]!["Name"]!.GetValue<string>(),
                InstanceId = configuration["Agent"]!["InstanceId"]!.GetValue<string>(),
                PollingSeconds = configuration["Agent"]!["PollingSeconds"]!.GetValue<int>(),
            },
            RegistrationSecret = configuration["RegistrationSecret"]!.GetValue<string>(),
        };

        foreach (var printer in configuration["Printers"]!.AsArray())
        {
            options.Printers.Add(new PrinterOptions
            {
                Key = printer!["Key"]!.GetValue<string>(),
                Name = printer["Name"]!.GetValue<string>(),
                Transport = PrinterTransportConverter.Parse(printer["Transport"]!.GetValue<string>()),
                Host = printer["Host"]?.GetValue<string>(),
                Port = printer["Port"]?.GetValue<int>(),
                SerialPort = printer["SerialPort"]?.GetValue<string>(),
                BaudRate = printer["BaudRate"]?.GetValue<int>() ?? 9600,
            });
        }

        Assert.Empty(AgentConfigurationValidator.Validate(options));
    }

    /// <summary>
    /// El fichero del ejemplo, buscado desde el propio repositorio.
    /// </summary>
    private static string ExamplePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PosModerno.Agent.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        return Path.Combine(directory.FullName, "src", "PosModerno.Agent", "appsettings.example.json");
    }
}
