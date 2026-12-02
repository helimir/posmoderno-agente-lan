using System.Net;

namespace PosModerno.Agent.Transport;

/// <summary>
/// Un FALLO de la API del servidor.
///
/// REGLA que fija esta clase: *el servidor dice por que*.
///
/// El `IsTransient` separa lo que se reintenta (un 5xx, la red) de lo que
/// no (un 422: el servidor rechazo la peticion y reintentar es lo mismo).
/// </summary>
public class AgentApiException : Exception
{
    public AgentApiException(string message, HttpStatusCode statusCode, bool isTransient)
        : base(message)
    {
        StatusCode = statusCode;
        IsTransient = isTransient;
    }

    public AgentApiException(string message, HttpStatusCode statusCode, bool isTransient, Exception innerException)
        : base(message, innerException)
    {
        StatusCode = statusCode;
        IsTransient = isTransient;
    }

    /// <summary>El codigo HTTP con el que contesto el servidor.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Si vale la pena reintentar.</summary>
    public bool IsTransient { get; }
}
