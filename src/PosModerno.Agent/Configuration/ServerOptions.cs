namespace PosModerno.Agent.Configuration;

/// <summary>
/// El SERVIDOR del POS al que el agente habla.
///
/// REGLA que fija esta clase: *la tienda se resuelve en el servidor, desde el
/// `agent_id` autenticado*. El `store_id` que viaja aqui es el que se DECLARA
/// en el registro, y el servidor lo usa para resolver la fila del agente.
/// </summary>
public sealed class ServerOptions
{
    /// <summary>La URL base del servidor. Obligatoria, y siempre HTTPS.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>La tienda del agente. Se declara en el registro.</summary>
    public int StoreId { get; set; }
}
