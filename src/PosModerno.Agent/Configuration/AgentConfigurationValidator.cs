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
///
/// Y EL CANAL TIENE TRES RAMAS, Y NINGUNA MAS:
///
///  1. `https://` -> vale. Siempre.
///  2. `http://` hacia el LOOPBACK -> vale SOLO si la excepcion esta
///     permitida (el entorno o la configuracion).
///  3. `http://` hacia cualquier otro host -> NO vale, y el error es el de
///     siempre.
///
/// Y LA VALIDACION DE CERTIFICADOS NO SE TOCA: en `http://` no hay
/// certificado que validar, y en `https://` sigue mandando la validacion
/// normal.
/// </summary>
public static class AgentConfigurationValidator
{
    /// <summary>
    /// Devuelve la lista de errores. Vacia = configuracion valida.
    /// </summary>
    /// <param name="options">La configuracion.</param>
    public static IReadOnlyList<string> Validate(AgentOptions options) =>
        Validate(options, ServerEndpointPolicy.ProductionEnvironment);

    /// <summary>
    /// Devuelve la lista de errores, con el ENTORNO del proceso.
    /// </summary>
    /// <param name="options">La configuracion.</param>
    /// <param name="environmentName">
    /// El entorno del proceso. Es el que decide, por defecto, si la
    /// excepcion del loopback esta permitida: `Development` si, cualquier
    /// otro no.
    /// </param>
    public static IReadOnlyList<string> Validate(AgentOptions options, string? environmentName)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        ValidateServer(options.Server, errors, environmentName);
        ValidateIdentity(options.Agent, errors);
        ValidatePrinters(options.Printers, errors);
        ValidateTokenStore(options.TokenStore, errors);

        return errors;
    }

    /// <summary>
    /// Lanza la excepcion con TODOS los errores, o no hace nada si la
    /// configuracion es valida.
    /// </summary>
    /// <param name="options">La configuracion.</param>
    public static void ValidateOrThrow(AgentOptions options) =>
        ValidateOrThrow(options, ServerEndpointPolicy.ProductionEnvironment);

    /// <summary>
    /// Lanza la excepcion con TODOS los errores, o no hace nada si la
    /// configuracion es valida.
    /// </summary>
    /// <param name="options">La configuracion.</param>
    /// <param name="environmentName">El entorno del proceso.</param>
    public static void ValidateOrThrow(AgentOptions options, string? environmentName)
    {
        var errors = Validate(options, environmentName);

        if (errors.Count == 0)
        {
            return;
        }

        throw new AgentConfigurationException(
            "La configuracion del agente no es valida:" +
            Environment.NewLine +
            string.Join(Environment.NewLine, errors.Select(error => "  - " + error)));
    }

    private static void ValidateServer(ServerOptions server, List<string> errors, string? environmentName)
    {
        if (string.IsNullOrWhiteSpace(server.BaseUrl))
        {
            errors.Add("Server.BaseUrl es obligatoria: la direccion del servidor del POS.");
        }
        else if (!Uri.TryCreate(server.BaseUrl, UriKind.Absolute, out var uri))
        {
            errors.Add($"Server.BaseUrl no es una URL absoluta: '{server.BaseUrl}'.");
        }
        else if (!EsCanalAdmisible(server, uri, environmentName))
        {
            // El canal del agente lleva el token en la cabecera y los bytes
            // fiscales del comprobante: sin TLS, el trafico de la LAN vale
            // tanto como la credencial de la caja.
            //
            // Y LA EXCEPCION: el `http://` hacia el LOOPBACK, donde el
            // trafico no sale de la maquina, y solo si la excepcion esta
            // permitida. En cualquier otro host, el error es el de siempre.
            errors.Add(
                $"Server.BaseUrl tiene que ser HTTPS: '{server.BaseUrl}'. " +
                "La validacion de certificados no se desactiva nunca.");
        }

        if (server.StoreId <= 0)
        {
            errors.Add("Server.StoreId tiene que ser el identificador de una tienda de verdad.");
        }
    }

    /// <summary>
    /// ¿El canal es admisible? Las TRES ramas, y ninguna mas.
    /// </summary>
    private static bool EsCanalAdmisible(ServerOptions server, Uri uri, string? environmentName)
    {
        // 1. `https://` -> SIEMPRE.
        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 2. `http://` hacia el LOOPBACK -> solo si la excepcion esta
        //    permitida (el entorno o la configuracion).
        if (ServerEndpointPolicy.IsInsecureLoopback(uri)
            && ServerEndpointPolicy.AllowsInsecureLoopback(server, environmentName))
        {
            return true;
        }

        // 3. Cualquier otra cosa: `http://` hacia otro host, o un esquema
        //    que no es ni `http` ni `https`.
        return false;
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
