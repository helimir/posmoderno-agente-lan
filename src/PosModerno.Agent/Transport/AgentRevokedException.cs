using System.Net;

namespace PosModerno.Agent.Transport;

/// <summary>
/// El token esta REVOCADO.
///
/// REGLA que fija esta excepcion: *un 401 significa "revocado", y el agente
/// PARA*.
///
/// No reintenta en bucle, no se auto-registra y no vuelve a pedir el
/// secreto. Un token revocado es una decision del operador: el agente se
/// queda quieto y lo dice en el log, y quien lo arregla es una persona.
///
/// Y ES DISTINTO DE UN 5xx: un 5xx es el servidor caido, y ahi si se
/// reintenta.
/// </summary>
public sealed class AgentRevokedException : AgentApiException
{
    public AgentRevokedException(string message)
        : base(message, HttpStatusCode.Unauthorized, isTransient: false)
    {
    }
}
