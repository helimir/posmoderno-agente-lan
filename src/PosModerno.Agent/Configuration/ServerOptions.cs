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
    /// <summary>
    /// La URL base del servidor. Obligatoria, y HTTPS salvo hacia el
    /// LOOPBACK (y solo si la excepcion esta permitida).
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>La tienda del agente. Se declara en el registro.</summary>
    public int StoreId { get; set; }

    /// <summary>
    /// Si se permite el `http://` hacia el LOOPBACK.
    ///
    /// `null` (lo que no dice la configuracion) = lo decide el ENTORNO del
    /// proceso: `Development` lo permite, cualquier otro no. Declararlo
    /// manda sobre el entorno: `false` lo apaga en desarrollo, y `true` lo
    /// enciende en produccion.
    ///
    /// Y ESTO NO TOCA LA VALIDACION DE CERTIFICADOS: en `http://` no hay
    /// certificado, y en `https://` sigue mandando la validacion normal.
    /// </summary>
    public bool? AllowInsecureLoopback { get; set; }
}
