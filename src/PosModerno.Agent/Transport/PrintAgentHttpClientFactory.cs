using System.Net;

namespace PosModerno.Agent.Transport;

/// <summary>
/// La FABRICA del cliente HTTP.
///
/// REGLA que fija esta clase: *la validacion de certificados NO se
/// desactiva*.
///
/// No hay ninguna excepcion, ni un parametro "en pruebas", ni un "porque el
/// certificado es del servidor del cliente". Un certificado invalido es un
/// fallo de configuracion, y se dice.
///
/// Y POR QUE LAS PRUEBAS NO NECESITAN UN CERTIFICADO DE MENTIRA: las
/// pruebas usan un `HttpMessageHandler` falso. No hay red, ni servidor, ni
/// TLS: hay un manejador que responde lo que la prueba quiere.
/// </summary>
public static class PrintAgentHttpClientFactory
{
    /// <summary>
    /// El tiempo maximo de una peticion. El long-poll del servidor espera
    /// hasta 30 segundos: el margen es para que la respuesta llegue, no para
    /// que la peticion se eternice.
    /// </summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Crea el manejador HTTP del agente.
    /// </summary>
    public static HttpClientHandler CreateHandler() => new()
    {
        // Aqui NO hay `ServerCertificateCustomValidationCallback`: la
        // validacion de certificados se queda como esta.
        //
        // Y el agente no sigue redirecciones: la API del servidor contesta
        // donde dice que contesta, y el token no viaja a ningun otro sitio.
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
    };

    /// <summary>
    /// Crea el cliente HTTP del agente.
    /// </summary>
    /// <param name="baseAddress">La URL base del servidor.</param>
    public static HttpClient Create(Uri baseAddress, TimeSpan? timeout = null) =>
        new(CreateHandler(), disposeHandler: true)
        {
            BaseAddress = baseAddress,
            Timeout = timeout ?? DefaultTimeout,
        };
}
