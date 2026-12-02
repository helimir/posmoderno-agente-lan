namespace PosModerno.Agent.Journal;

/// <summary>
/// El ESTADO de un trabajo en el journal.
///
/// REGLA que fija este enum: *los dos estados son terminales para el
/// agente*: o el papel salio, o se intento y fallo.
///
/// El "fallo" tambien es terminal: un trabajo que ya se intento no se
/// reimprime. Lo que se reintenta es el TICKET, desde el backoffice, con un
/// trabajo NUEVO.
/// </summary>
public enum JournalStatus
{
    /// <summary>El papel salio: los bytes se escribieron.</summary>
    Printed = 0,

    /// <summary>Se intento y fallo: no se vuelve a intentar con estos bytes.</summary>
    Failed = 1,
}
