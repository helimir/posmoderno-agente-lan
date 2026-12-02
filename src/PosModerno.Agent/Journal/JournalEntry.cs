namespace PosModerno.Agent.Journal;

/// <summary>
/// Una LINEA del journal.
///
/// REGLA que fija esta clase: *la linea dice que se escribio y con que hash*.
///
/// El `PayloadSha256` es el hash de los bytes del trabajo: es lo que permite
/// cerrar un trabajo sin dueño (el lease vencio) sin volver a imprimirlo, y
/// es lo que el agente comprueba ANTES de escribir.
/// </summary>
/// <param name="JobId">El trabajo del servidor.</param>
/// <param name="PrinterKey">La impresora donde se escribieron los bytes.</param>
/// <param name="PayloadSha256">El hash de los bytes escritos.</param>
/// <param name="Status">Si el papel salio o si se intento y fallo.</param>
/// <param name="BytesWritten">Cuantos bytes se escribieron.</param>
/// <param name="WrittenAtUtc">Cuando se escribieron, en UTC.</param>
/// <param name="Error">El motivo del fallo, si lo hubo.</param>
public sealed record JournalEntry(
    int JobId,
    string PrinterKey,
    string PayloadSha256,
    JournalStatus Status,
    int BytesWritten,
    string WrittenAtUtc,
    string? Error);
