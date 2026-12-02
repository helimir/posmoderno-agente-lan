namespace PosModerno.Agent.Journal;

/// <summary>
/// El JOURNAL LOCAL del agente.
///
/// REGLA que fija esta interfaz: *el agente consulta el journal ANTES de
/// escribir*.
///
/// Si el trabajo ya salio (o ya se intento), el agente no lo reimprime: lo
/// cierra y lo dice. Esa consulta es lo que convierte "al menos una vez" en
/// "efectivamente una vez".
/// </summary>
public interface IJournalStore
{
    /// <summary>
    /// Devuelve la ultima entrada del trabajo, o `null` si el trabajo no
    /// esta en el journal.
    /// </summary>
    Task<JournalEntry?> FindAsync(int jobId, CancellationToken cancellationToken);

    /// <summary>
    /// Anade una entrada. Se escribe de forma DURADABLE: la linea esta en el
    /// disco (con flush a disco) cuando este metodo devuelve.
    ///
    /// Y LA DURABILIDAD NO ES UN DETALLE: la linea del INTENTO se escribe
    /// ANTES de los bytes, y es lo unico que tapa el fallo de verdad. Si la
    /// linea se perdiera al apagar el equipo, el trabajo volveria a la cola
    /// sin rastro y el agente lo imprimiria por segunda vez.
    /// </summary>
    Task AppendAsync(JournalEntry entry, CancellationToken cancellationToken);
}
