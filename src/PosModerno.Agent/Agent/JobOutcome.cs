namespace PosModerno.Agent.Agent;

/// <summary>
/// El RESULTADO de procesar un trabajo.
///
/// REGLA que fija este enum: *cada camino del proceso se distingue*.
///
/// `Printed` es el unico camino en el que se escribieron bytes. Los demas
/// dicen por que no se escribieron, y por que el agente no lo va a
/// reintentar.
/// </summary>
public enum JobOutcome
{
    /// <summary>El papel salio: los bytes se escribieron y se'aviso.</summary>
    Printed = 0,

    /// <summary>
    /// El trabajo ya estaba en el journal: el papel ya habia salido. No se
    /// reimprime; se cierra el trabajo y se dice.
    /// </summary>
    AlreadyPrinted = 1,

    /// <summary>
    /// El trabajo ya se habia intentado y fallo. No se reintenta con estos
    /// bytes: el ticket se vuelve a pedir desde el backoffice.
    /// </summary>
    AlreadyAttempted = 2,

    /// <summary>No se pudo imprimir: el payload, la impresora o la red fallaron.</summary>
    Failed = 3,
}
