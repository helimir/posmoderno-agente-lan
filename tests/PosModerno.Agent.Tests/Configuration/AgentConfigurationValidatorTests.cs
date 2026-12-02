using PosModerno.Agent.Configuration;

namespace PosModerno.Agent.Tests.Configuration;

/// <summary>
/// La CONFIGURACION del agente.
///
/// REGLA que fija este fichero: *la configuracion se valida ANTES de que el
/// agente hable con nadie*, y un servidor que no sea HTTPS es un error de
/// configuracion, no una opcion.
///
/// El canal del agente lleva el token en la cabecera `Authorization` y los
/// bytes fiscales del comprobante: sin TLS, el trafico de la LAN vale tanto
/// como la credencial de la caja. Por eso el agente NO acepta un `BaseUrl`
/// que no sea HTTPS, ni siquiera para "probar".
/// </summary>
public sealed class AgentConfigurationValidatorTests
{
    [Fact(DisplayName = "una configuracion valida no produce ningun error")]
    public void A_valid_configuration_produces_no_errors()
    {
        var options = ValidOptions();

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Empty(errors);
    }

    [Fact(DisplayName = "el servidor tiene que ser HTTPS: sin TLS el token viaja en claro")]
    public void The_server_must_be_https()
    {
        var options = ValidOptions();
        options.Server.BaseUrl = "http://pos.ejemplo.com";

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("HTTPS", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "una URL de servidor que no es una URL absoluta se rechaza")]
    public void The_server_url_must_be_an_absolute_url()
    {
        var options = ValidOptions();
        options.Server.BaseUrl = "pos.ejemplo.com";

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("BaseUrl", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "la tienda del agente tiene que ser una tienda de verdad")]
    public void The_store_must_be_a_real_store()
    {
        var options = ValidOptions();
        options.Server.StoreId = 0;

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("StoreId", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "el nombre y el instance_id del agente son obligatorios")]
    public void The_agent_name_and_instance_id_are_mandatory()
    {
        var options = ValidOptions();
        options.Agent.Name = "";
        options.Agent.InstanceId = "   ";

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("Name", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("InstanceId", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "el agente tiene que declarar al menos una impresora")]
    public void The_agent_needs_at_least_one_printer()
    {
        var options = ValidOptions();
        options.Printers.Clear();

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("Printers", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "una impresora TCP necesita host y puerto")]
    public void A_tcp_printer_needs_a_host_and_a_port()
    {
        var options = ValidOptions();
        options.Printers[0].Host = "";
        options.Printers[0].Port = 0;

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("Host", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("Port", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "una impresora de puerto serie necesita el nombre del puerto COM")]
    public void A_serial_printer_needs_the_com_port_name()
    {
        var options = ValidOptions();
        options.Printers[0].Transport = PrinterTransport.Com;
        options.Printers[0].Host = null;
        options.Printers[0].Port = null;
        options.Printers[0].SerialPort = "";

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("SerialPort", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "dos impresoras no pueden compartir la misma clave")]
    public void Two_printers_cannot_share_the_same_key()
    {
        var options = ValidOptions();
        options.Printers.Add(new PrinterOptions
        {
            Key = options.Printers[0].Key,
            Name = "Otra termica",
            Transport = PrinterTransport.Tcp,
            Host = "192.168.1.51",
            Port = 9100,
        });

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("Key", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "un transporte de impresora desconocido se rechaza")]
    public void An_unknown_printer_transport_is_rejected()
    {
        var options = ValidOptions();
        options.Printers[0].Transport = (PrinterTransport)99;

        var errors = AgentConfigurationValidator.Validate(options);

        Assert.Contains(errors, error => error.Contains("Transport", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "el transporte se lee por su nombre: tcp y com, con serial como sinonimo de com")]
    public void The_transport_is_read_by_its_name()
    {
        Assert.Equal(PrinterTransport.Tcp, PrinterTransportConverter.Parse("tcp"));
        Assert.Equal(PrinterTransport.Com, PrinterTransportConverter.Parse("com"));
        Assert.Equal(PrinterTransport.Com, PrinterTransportConverter.Parse("serial"));
        Assert.Equal(PrinterTransport.Com, PrinterTransportConverter.Parse("COM"));
    }

    [Fact(DisplayName = "un transporte escrito a mano que no existe no se inventa: se dice")]
    public void An_unknown_transport_name_is_not_invented()
    {
        var exception = Assert.Throws<AgentConfigurationException>(
            () => PrinterTransportConverter.Parse("bluetooth"));

        Assert.Contains("bluetooth", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "una configuracion invalida se puede lanzar con todos sus errores")]
    public void An_invalid_configuration_can_be_thrown_with_all_its_errors()
    {
        var options = ValidOptions();
        options.Server.BaseUrl = "http://pos.ejemplo.com";
        options.Agent.Name = "";

        var exception = Assert.Throws<AgentConfigurationException>(
            () => AgentConfigurationValidator.ValidateOrThrow(options));

        Assert.Contains("BaseUrl", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Name", exception.Message, StringComparison.Ordinal);
    }

    private static AgentOptions ValidOptions() => new()
    {
        Server = new ServerOptions { BaseUrl = "https://pos.ejemplo.com", StoreId = 1 },
        Agent = new AgentIdentityOptions { Name = "Caja del mostrador", InstanceId = "caja-01", PollingSeconds = 25 },
        Printers =
        [
            new PrinterOptions
            {
                Key = "TERM-01",
                Name = "Termica mostrador",
                Transport = PrinterTransport.Tcp,
                Host = "192.168.1.50",
                Port = 9100,
            },
        ],
    };
}
