using PosModerno.Agent.Journal;

namespace PosModerno.Agent.Tests.Fakes;

/// <summary>
/// El doble del JOURNAL que lleva el ORDEN de los hechos.
///
/// REGLA que fija este doble: *el journal va ANTES del papel*.
///
/// El orden es lo que hace que el agente no imprima dos veces: si la linea
/// del intento no esta en el disco cuando el escritor recibe los bytes, un
/// crash entre el papel y el journal volveria a imprimir el mismo ticket.
/// </summary>
public sealed class RecordingJournalStore : IJournalStore
{
    private readonly Dictionary<int, JournalEntry> _entries = [];

    /// <summary>Los hechos, en orden: `find`, `append:Attempted`, `append:Printed`...</summary>
    public List<string> Events { get; } = [];

    /// <summary>El fallo que se lanza al escribir una linea de este estado.</summary>
    public Func<JournalEntry, Exception?>? Failure { get; set; }

    public Task<JournalEntry?> FindAsync(int jobId, CancellationToken cancellationToken)
    {
        Events.Add("find");

        return Task.FromResult(_entries.GetValueOrDefault(jobId));
    }

    public Task AppendAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        Events.Add("append:" + entry.Status);

        if (Failure?.Invoke(entry) is Exception failure)
        {
            throw failure;
        }

        _entries[entry.JobId] = entry;

        return Task.CompletedTask;
    }
}
