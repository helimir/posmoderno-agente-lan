namespace PosModerno.Agent.Authentication;

/// <summary>
/// La CREDENCIAL del agente.
///
/// REGLA que fija este clase: *la credencial son DOS cosas*: el token y el
/// identificador del agente.
///
/// El servidor fuerza que las dos digan lo mismo: un token de la tienda A no
/// imprime en la tienda B. Y la tienda sale del `agent_id` autenticado,
/// nunca del cuerpo de la peticion.
/// </summary>
/// <param name="AgentId">El identificador del agente en el servidor.</param>
/// <param name="Token">El token en claro. Solo se guarda cifrado (DPAPI).</param>
/// <param name="InstanceId">La identidad de la instalacion.</param>
public sealed record AgentCredentials(int AgentId, string Token, string InstanceId);
