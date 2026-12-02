using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PosModerno.Agent.Journal;

/// <summary>
/// El journal en un fichero JSONL: una linea por hecho.
///
/// REGLA que fija esta clase: *una linea por hecho, y el hecho del intento
/// va ANTES del papel*.
///
/// El formato es JSONL (un JSON por linea) porque el journal SOLO crece: se
/// anade al final y nunca se reescribe. Un reinicio del agente lo relee
/// entero.
///
/// Y LAS LINEAS DE UN TRABAJO: dos. La del INTENTO (`Attempted`), escrita
/// antes de los bytes, y la de EXITO (`Printed`), escrita despues. La
/// ultima linea de un trabajo es la que manda.
///
/// Y LA DURABILIDAD: la linea se escribe con `flush a disco` ANTES de que
/// este metodo devuelva. Es lo que tapa el crash entre el papel y el aviso
/// al servidor: si el agente se muere despues de imprimir, el journal
/// sigue diciendo que el trabajo se toco, y el ticket no se reimprime.
/// </summary>
public sealed class JsonlJournalStore : IJournalStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;
    private readonly Lock _gate = new();
    private readonly Dictionary<int, JournalEntry> _entries = [];

    /// <summary>
    /// Crea el journal sobre el fichero indicado y lo relee del disco.
    /// </summary>
    public JsonlJournalStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        _path = path;
        Load();
    }

    /// <inheritdoc />
    public Task<JournalEntry?> FindAsync(int jobId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            return Task.FromResult(_entries.GetValueOrDefault(jobId));
        }
    }

    /// <inheritdoc />
    public Task AppendAsync(JournalEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        var line = JsonSerializer.Serialize(entry, JsonOptions) + "\n";

        lock (_gate)
        {
            var directory = Path.GetDirectoryName(_path);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // `flushToDisk`: la linea esta en el disco cuando se devuelve el
            // control. Es lo que tapa el crash entre el papel y el aviso.
            using (var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                var bytes = Encoding.UTF8.GetBytes(line);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            _entries[entry.JobId] = entry;
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Relee el journal del disco. El ultima entrada de un trabajo es la que
    /// manda: el journal es un registro de INTENTOS.
    /// </summary>
    private void Load()
    {
        if (!File.Exists(_path))
        {
            return;
        }

        var lines = File.ReadAllLines(_path);

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JournalEntry? entry;

            try
            {
                entry = JsonSerializer.Deserialize<JournalEntry>(line, JsonOptions);
            }
            catch (JsonException)
            {
                // Una linea corrupta (un corte de luz a mitad de escritura)
                // no puede impedir que el agente arranque: se salta y se
                // sigue. El journal es un registro, no un indice critico.
                continue;
            }

            if (entry is not null)
            {
                _entries[entry.JobId] = entry;
            }
        }
    }
}
