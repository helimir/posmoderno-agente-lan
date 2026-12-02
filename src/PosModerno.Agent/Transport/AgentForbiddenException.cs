using System.Net;

namespace PosModerno.Agent.Transport;

/// <summary>
/// El servidor RECHAZO la peticion.
///
/// REGLA que fija esta excepcion: *un 403 no es un token revocado, pero
/// tampoco es un fallo pasajero*.
///
/// El servidor devuelve 403 cuando el canal esta apagado, cuando la
/// identidad no cuadra o cuando el TLS no esta. Son decisiones del
/// operador: el agente lo dice y espera, pero no entra en un bucle de
/// peticiones.
/// </summary>
public sealed class AgentForbiddenException : AgentApiException
{
    public AgentForbiddenException(string message)
        : base(message, HttpStatusCode.Forbidden, isTransient: false)
    {
    }
}
