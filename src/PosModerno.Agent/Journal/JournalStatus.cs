namespace PosModerno.Agent.Journal;

/// <summary>
/// El ESTADO de un trabajo en el journal.
///
/// REGLA que fija este enum: *los tres estados son terminales para el
/// agente*: o el papel salio, o se intento y fallo, o se va a imprimir.
///
/// Y EL INTENTO VA PRIMERO: el `Attempted` se escribe **antes** de los bytes,
/// porque es la linea que tapa el fallo de verdad.
///
/// Si el journal se escribiera despues del papel, un proceso que muriese
/// entre los dos dejaria el trabajo sin rastro: el lease venceria, el
/// barrido lo devolveria a la cola, el agente lo volveria a recibir, no
/// encontraria nada en el journal y **imprimiria el mismo ticket otra vez**.
/// Y un ticket duplicado es PEOR que un ticket pendiente.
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

    /// <summary>
    /// Se va a imprimir: la linea se escribe ANTES de los bytes.
    ///
    /// While exists, el papel puede o no haber salido: el agente no puede
    /// saberlo. Por eso el trabajo se cierra como `failed` (nadie afirma
    /// que salio algo que no se puede probar) y lo que se reintenta es el
    /// ticket, desde el backoffice.
    /// </summary>
    Attempted = 2,
}
