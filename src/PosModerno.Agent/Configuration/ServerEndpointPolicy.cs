using System.Net;

namespace PosModerno.Agent.Configuration;

/// <summary>
/// La POLITICA del canal del agente.
///
/// REGLA que fija esta clase: *el trafico en claro solo se permite hacia el
/// LOOPBACK, y solo si el ENTORNO o la configuracion lo permiten*.
///
/// EL MOTIVO: el token del agente viaja en la cabecera `Authorization` y los
/// bytes del comprobante son datos fiscales. Sin TLS, el trafico de la LAN
/// vale tanto como la credencial de la caja. Por eso el `http://` esta
/// PROHIBIDO... salvo hacia el LOOPBACK, donde no hay red de por medio: el
/// trafico no sale de la maquina y el token no se puede espiar por el cable.
///
/// Y LA EXCEPCION ES UNA EXCEPCION, CON TRES RAMAS Y NINGUNA MAS:
///
///  1. `https://` -> SIEMPRE. Es la regla.
///  2. `http://` hacia el LOOPBACK -> solo si la excepcion esta permitida.
///  3. `http://` hacia cualquier otro host -> NUNCA. El error es el de
///     siempre.
///
/// Y LA VALIDACION DE CERTIFICADOS NO SE TOCA: en `http://` no hay
/// certificado, y en `https://` sigue mandando la validacion normal. Esta
/// clase no tiene nada que ver con los certificados.
///
/// Y EL ENTORNO MANDA POR DEFECTO: en `Development` la excepcion esta
/// permitida (para poder probar el canal contra el servidor de desarrollo,
/// que en `local` no exige TLS), y en cualquier otro entorno no lo esta. La
/// CONFIGURACION puede apagar la excepcion en desarrollo, y encenderla en
/// produccion: quien decide, siempre, es una persona.
/// </summary>
public static class ServerEndpointPolicy
{
    /// <summary>
    /// El entorno que permite la excepcion por defecto.
    /// </summary>
    public const string DevelopmentEnvironment = "Development";

    /// <summary>
    /// El entorno que NO la permite: el de una caja, y el de una prueba.
    /// </summary>
    public const string ProductionEnvironment = "Production";

    /// <summary>
    /// ¿El entorno es el de desarrollo?
    /// </summary>
    public static bool IsDevelopment(string? environmentName) =>
        string.Equals(
            environmentName?.Trim(),
            DevelopmentEnvironment,
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// ¿Esta permitida la excepcion del loopback?
    ///
    /// La configuracion manda cuando lo dice; si no lo dice, manda el
    /// entorno: `Development` la permite, cualquier otro no.
    /// </summary>
    public static bool AllowsInsecureLoopback(ServerOptions server, string? environmentName)
    {
        ArgumentNullException.ThrowIfNull(server);

        return server.AllowInsecureLoopback ?? IsDevelopment(environmentName);
    }

    /// <summary>
    /// ¿La URL es el LOOPBACK? (`localhost`, `127.0.0.0/8` y `::1`).
    ///
    /// Un NOMBRE solo vale si es el loopback de toda la vida: `localhost`.
    /// Cualquier otro nombre puede apuntar a donde quiera, y un nombre que
    /// "parece" de loopback (`localhost.evil.com`) no lo es.
    /// </summary>
    public static bool IsLoopback(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        var host = uri.Host;

        // La IP de IPv6 viene con corchetes, y `IPAddress.Parse` no los
        // entiende.
        if (uri.HostNameType == UriHostNameType.IPv6)
        {
            host = host.Trim('[', ']');
        }

        if (IPAddress.TryParse(host, out var address))
        {
            return IPAddress.IsLoopback(address);
        }

        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("localhost.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// ¿La URL es `http://` hacia el LOOPBACK? Eso es lo unico que la
    /// excepcion permite.
    /// </summary>
    public static bool IsInsecureLoopback(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && IsLoopback(uri);
    }

    /// <summary>
    /// La URL en claro hacia el loopback, si la excepcion se aplica.
    ///
    /// Es lo que decide si el arranque tiene que avisar de que el canal va
    /// en claro.
    /// </summary>
    public static bool TryResolveInsecureLoopback(
        ServerOptions server,
        string? environmentName,
        out Uri uri)
    {
        ArgumentNullException.ThrowIfNull(server);

        uri = null!;

        if (!AllowsInsecureLoopback(server, environmentName))
        {
            return false;
        }

        if (!Uri.TryCreate(server.BaseUrl, UriKind.Absolute, out var uriDeLaUrl))
        {
            return false;
        }

        if (!IsInsecureLoopback(uriDeLaUrl))
        {
            return false;
        }

        uri = uriDeLaUrl;

        return true;
    }

    /// <summary>
    /// El AVISO de arranque: que va en claro, por que se permite, y a quien.
    ///
    /// El host va en el aviso porque un aviso sin destinatario no dice nada:
    /// el que lee el log tiene que saber QUE servidor es el que esta en
    /// claro.
    /// </summary>
    public static string InsecureLoopbackWarning(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        return
            $"El servidor {uri.Host} se alcanza EN CLARO (http, sin TLS): el token y los bytes " +
            "del ticket viajan sin cifrar. Solo se permite porque el destino es el LOOPBACK de " +
            "esta maquina (localhost, 127.0.0.1 o ::1): el trafico no sale de la maquina. " +
            "En cualquier otro host el agente NO arranca.";
    }

    /// <summary>
    /// El HOST del servidor, para los avisos que lo nombran.
    /// </summary>
    public static string HostOf(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return string.Empty;
        }

        return Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            ? uri.Host
            : baseUrl.Trim();
    }
}
