namespace PosModerno.Agent.Configuration;

/// <summary>
/// La VALIDACION de la configuracion.
///
/// REGLA que fija esta clase: *una configuracion invalida se dice TODA junta y
/// ANTES de hablar con el servidor*.
///
/// El servidor exige TLS, la tienda tiene que existir y la impresora tiene
/// que tener destino. Un agente que arranca con la configuracion rota
/// falla en la caja, delante del cliente, y no en la tienda.
/// </summary>
public static class AgentConfigurationValidator
{
    /// <summary>
    /// Devuelve la lista de errores. Vacia = configuracion valida.
    /// </summary>
    public static IReadOnlyList<string> Validate(AgentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        ValidateServer(options.Server, errors);
        ValidateIdentity(options.Agent, errors);
        ValidatePrinters(options.Printers, errors);
        ValidateTokenStore(options.TokenStore, errors);

        return errors;
    }

    /// <summary>
    /// Lanza la excepcion con TODOS los errores, o no hace nada si la
    /// configuracion es valida.
    /// </summary>
    public static void ValidateOrThrow(AgentOptions options)
    {
        var errors = Validate(options);

        if (errors.Count == 0)
        {
            return;
        }

        throw new AgentConfigurationException(
            "La configuracion del agente no es valida:" +
            Environment.NewLine +
            string.Join(Environment.NewLine, errors.Select(error => "  - " + error)));
    }

    private static void ValidateServer(ServerOptions server, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(server.BaseUrl))
        {
            errors.Add("Server.BaseUrl es obligatoria: la direccion del servidor del POS.");
        }
        else if (!Uri.TryCreate(server.BaseUrl, UriKind.Absolute, out var uri))
        {
            errors.Add($"Server.BaseUrl no es una URL absoluta: '{server.BaseUrl}'.");
        }
        else if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            // El canal del agente lleva el token en la cabecera y los bytes
            // fiscales del comprobante: sin TLS, el trafico de la LAN vale
            // tanto como la credencial de la caja.
            errors.Add(
                $"Server.BaseUrl tiene que ser HTTPS: '{server.BaseUrl}'. " +
                "La validacion de certificados no se desactiva nunca.");
        }

        if (server.StoreId <= 0)
        {
            errors.Add("Server.StoreId tiene que ser el identificador de una tienda de verdad.");
        }
    }

    private static void ValidateIdentity(AgentIdentityOptions agent, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(agent.Name))
        {
            errors.Add("Agent.Name es obligatorio: es la etiqueta del agente.");
        }

        if (string.IsNullOrWhiteSpace(agent.InstanceId))
        {
            // La `InstanceId` es la identidad: sin ella, el servidor no puede
            // reconocer un terminal reinstalado.
            errors.Add("Agent.InstanceId es obligatorio: es la identidad de la instalacion.");
        }

        if (agent.PollingSeconds <= 0)
        {
            errors.Add("Agent.PollingSeconds tiene que ser un numero positivo.");
        }

        if (agent.RotateTokenAfterHours < 0)
        {
            errors.Add("Agent.RotateTokenAfterHours no puede ser negativo.");
        }
    }

    private static void ValidatePrinters(List<PrinterOptions> printers, List<string> errors)
    {
        if (printers.Count == 0)
        {
            errors.Add("Printers tiene que declarar al menos una impresora.");
            return;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var printer in printers)
        {
            if (string.IsNullOrWhiteSpace(printer.Key))
            {
                errors.Add("Cada impresora necesita una Key: es el printer_key de los trabajos.");
            }
            else if (!seen.Add(printer.Key.Trim()))
            {
                errors.Add($"La Key '{printer.Key}' esta repetida: cada impresora tiene su clave.");
            }

            if (string.IsNullOrWhiteSpace(printer.Name))
            {
                errors.Add($"La impresora '{printer.Key}' necesita un Name.");
            }

            switch (printer.Transport)
            {
                case PrinterTransport.Tcp:
                    if (string.IsNullOrWhiteSpace(printer.Host))
                    {
                        errors.Add($"La impresora '{printer.Key}' necesita un Host.");
                    }

                    if (printer.Port is null or <= 0 or > 65535)
                    {
                        errors.Add($"La impresora '{printer.Key}' necesita un Port valido (1-65535).");
                    }

                    break;

                case PrinterTransport.Com:
                    if (string.IsNullOrWhiteSpace(printer.SerialPort))
                    {
                        errors.Add($"La impresora '{printer.Key}' necesita un SerialPort (por ejemplo, COM3).");
                    }

                    if (printer.BaudRate <= 0)
                    {
                        errors.Add($"La impresora '{printer.Key}' necesita un BaudRate valido.");
                    }

                    break;

                default:
                    errors.Add($"La impresora '{printer.Key}' tiene un Transport desconocido.");
                    break;
            }

            if (printer.SettleMilliseconds < 0)
            {
                errors.Add($"La impresora '{printer.Key}' no puede tener un SettleMilliseconds negativo.");
            }

            if (printer.TimeoutMilliseconds <= 0)
            {
                errors.Add($"La impresora '{printer.Key}' necesita un TimeoutMilliseconds positivo.");
            }
        }
    }

    private static void ValidateTokenStore(TokenStoreOptions tokenStore, List<string> errors)
    {
        var scope = tokenStore.Scope.Trim();

        if (!string.Equals(scope, "LocalMachine", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(scope, "CurrentUser", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"TokenStore.Scope tiene que ser 'LocalMachine' o 'CurrentUser': '{tokenStore.Scope}'.");
        }
    }
}
