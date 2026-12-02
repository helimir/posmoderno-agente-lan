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
    /// Anade una entrada. Se escribe de forma duradera: el journal es lo
    /// que tapa el crash entre el papel y el aviso al servidor.
    /// </summary>
    Task AppendAsync(JournalEntry entry, CancellationToken cancellationToken);
}
