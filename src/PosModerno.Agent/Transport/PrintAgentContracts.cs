using System.Text.Json.Serialization;

namespace PosModerno.Agent.Transport;

/// <summary>
/// La PETICION del registro.
///
/// REGLA que fija esta clase: *el registro declara nombre, tienda e
/// instalacion*.
///
/// La `instance_id` es la identidad: un re-registro de la MISMA instalacion
/// es el terminal reinstalado y mata el token anterior. El nombre es una
/// etiqueta: dos agentes con el mismo nombre NO se pisan.
/// </summary>
public sealed record RegisterRequest(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("store_id")] int StoreId,
    [property: JsonPropertyName("instance_id")] string InstanceId);

/// <summary>
/// La RESPUESTA del registro.
///
/// REGLA que fija esta clase: *el token llega EN CLARO, una sola vez*.
///
/// En la tabla del servidor solo queda su hash. Por eso el agente lo guarda
/// (cifrado) en el instante en que lo recibe, y no puede volver a pedirlo.
/// </summary>
public sealed record RegisterResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("agent_id")] int AgentId,
    [property: JsonPropertyName("instance_id")] string InstanceId,
    [property: JsonPropertyName("replaced")] bool Replaced,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("poll_after_ms")] int PollAfterMs);

/// <summary>
/// El INVENTARIO de una impresora, tal y como lo declara el agente.
///
/// REGLA que fija esta clase: *el heartbeat anuncia lo que el agente PUEDE
/// hacer*.
///
/// El servidor lo guarda y avisa de los destinos de la tienda que este
/// inventario no cubre. El aviso NO es un rechazo: una impresora apagada no
/// es un destino descartado.
/// </summary>
public sealed record PrinterDeclaration(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("profile")] string? Profile = null,
    [property: JsonPropertyName("char_per_line")] int? CharPerLine = null,
    [property: JsonPropertyName("status")] string? Status = null);

/// <summary>
/// El CUERPO del latido.
///
/// REGLA que fija esta clase: *el cuerpo del latido es opcional*. Un agente
/// que no declara inventario no borra lo que habia dicho antes.
/// </summary>
public sealed record HeartbeatRequest(
    [property: JsonPropertyName("printers")] IReadOnlyList<PrinterDeclaration> Printers,
    [property: JsonPropertyName("capabilities")] IReadOnlyList<string> Capabilities);

/// <summary>
/// La RESPUESTA del latido.
///
/// REGLA que fija esta clase: *el numero que se le dice al agente es el
/// numero de trabajos que ese agente puede tomar*, y el `poll_after_ms` es
/// lo que el servidor manda esperar.
/// </summary>
public sealed record HeartbeatResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("pending_jobs")] int PendingJobs,
    [property: JsonPropertyName("poll_after_ms")] int PollAfterMs,
    [property: JsonPropertyName("warnings")] IReadOnlyList<PrintWarning>? Warnings);

/// <summary>
/// Un AVISO del servidor: un destino de la tienda que el inventario del
/// agente no cubre.
///
/// REGLA que fija esta clase: *el aviso no es un rechazo*. Se informa y se
/// sigue.
/// </summary>
public sealed record PrintWarning(
    [property: JsonPropertyName("target_id")] int TargetId,
    [property: JsonPropertyName("reason")] string Reason);

/// <summary>
/// Un TRABAJO de impresion.
///
/// REGLA que fija esta clase: *el trabajo trae BYTES y su hash, y nada mas*.
///
/// No hay lineas, ni titulo, ni plantilla: el agente no interpreta el
/// ticket. Y el `payload_sha256` es la prueba de custodia: es lo que
/// demuestra que el trabajo era de este agente.
/// </summary>
public sealed record PrintJobDto(
    [property: JsonPropertyName("job_id")] int JobId,
    [property: JsonPropertyName("target_id")] int TargetId,
    [property: JsonPropertyName("printer_key")] string PrinterKey,
    [property: JsonPropertyName("payload_b64")] string PayloadB64,
    [property: JsonPropertyName("payload_sha256")] string PayloadSha256,
    [property: JsonPropertyName("copies")] int Copies,
    [property: JsonPropertyName("charset")] string Charset,
    [property: JsonPropertyName("char_per_line")] int CharPerLine);

/// <summary>
/// La RESPUESTA del long-poll.
/// </summary>
public sealed record JobsResponse(
    [property: JsonPropertyName("jobs")] IReadOnlyList<PrintJobDto> Jobs);

/// <summary>
/// El RESULTADO que informa el agente.
///
/// REGLA que fija esta clase: *el hash de los bytes es OBLIGATORIO*.
///
/// Sin el, el servidor no puede distinguir "el agente que imprimio" de "un
/// agente cualquiera de la tienda". El hash es la custodia.
/// </summary>
public sealed record PrintResultRequest(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("payload_sha256")] string PayloadSha256,
    [property: JsonPropertyName("error")] string? Error = null);

/// <summary>
/// La RESPUESTA del resultado.
///
/// REGLA que fija esta clase: *un resultado repetido no cambia nada y no es
/// un error*. El servidor devuelve el estado actual del trabajo.
/// </summary>
public sealed record PrintResultResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("job_status")] string JobStatus);

/// <summary>
/// La RESPUESTA de la rotacion.
///
/// REGLA que fija esta clase: *el token nuevo llega en claro, una sola vez*.
/// El anterior sigue valiendo un rato (ventana de gracia), para que el token
/// nuevo llegue sin dejar la caja muda.
/// </summary>
public sealed record RotateResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("agent_id")] int AgentId,
    [property: JsonPropertyName("token")] string Token,
    [property: JsonPropertyName("token_valid_until")] string TokenValidUntil);
