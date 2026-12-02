using PosModerno.Agent.Journal;

namespace PosModerno.Agent.Tests.Journal;

/// <summary>
/// El JOURNAL LOCAL del agente.
///
/// REGLA que fija este fichero: *el journal es lo que hace "efectivamente
/// una vez"*.
///
/// El crash que el journal tapa es el del AGENTE: el proceso muere entre
/// escribir el papel y avisar al servidor. El servidor ve que el trabajo no
/// tiene dueño (el lease vencio) y vuelve a ofrecerlo; si el agente lo
/// imprimiera otra vez, el cliente tendria DOS tickets.
///
/// Por eso el agente consulta el journal ANTES de escribir: si el trabajo ya
/// salio (o ya se intento), no lo reimprime: lo cierra y lo dice.
///
/// Y el journal es un JSONL: una linea por trabajo, para poder appendear sin
/// reescribir el fichero entero.
/// </summary>
public sealed class JsonlJournalStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    public JsonlJournalStoreTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el journal guarda una linea por trabajo, con su estado y su hash")]
    public async Task The_journal_keeps_one_line_per_job_with_its_status_and_hash()
    {
        var path = Path.Combine(_directory, "journal.jsonl");
        var store = new JsonlJournalStore(path);

        await store.AppendAsync(
            new JournalEntry(7, "TERM-01", "abc123", JournalStatus.Printed, 512, "2026-12-01T10:00:00Z", null),
            CancellationToken.None);

        var lines = File.ReadAllLines(path);

        Assert.Single(lines);
        Assert.Contains("\"jobId\":7", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"payloadSha256\":\"abc123\"", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Printed\"", lines[0], StringComparison.Ordinal);
    }

    [Fact(DisplayName = "el journal recuerda el trabajo ya impreso")]
    public async Task The_journal_remembers_the_printed_job()
    {
        var path = Path.Combine(_directory, "journal.jsonl");
        var store = new JsonlJournalStore(path);

        await store.AppendAsync(
            new JournalEntry(9, "TERM-01", "abc123", JournalStatus.Printed, 512, "2026-12-01T10:00:00Z", null),
            CancellationToken.None);

        var found = await store.FindAsync(9, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(JournalStatus.Printed, found.Status);
        Assert.Equal("abc123", found.PayloadSha256);
        Assert.Equal(512, found.BytesWritten);
    }

    [Fact(DisplayName = "un trabajo que no esta en el journal no se encuentra")]
    public async Task A_job_that_is_not_in_the_journal_is_not_found()
    {
        var store = new JsonlJournalStore(Path.Combine(_directory, "journal.jsonl"));

        Assert.Null(await store.FindAsync(404, CancellationToken.None));
    }

    [Fact(DisplayName = "el journal sobrevive a que el agente se reinicie: se vuelve a leer del disco")]
    public async Task The_journal_survives_a_restart_and_is_read_from_the_disk()
    {
        var path = Path.Combine(_directory, "journal.jsonl");

        var first = new JsonlJournalStore(path);
        await first.AppendAsync(
            new JournalEntry(11, "TERM-01", "hash-11", JournalStatus.Failed, 0, "2026-12-01T10:00:00Z", "la impresora no responde"),
            CancellationToken.None);

        // El agente se reinicia: el journal se vuelve a leer del disco.
        var second = new JsonlJournalStore(path);
        var found = await second.FindAsync(11, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(JournalStatus.Failed, found.Status);
        Assert.Equal("la impresora no responde", found.Error);
    }

    [Fact(DisplayName = "el ultimo estado del trabajo es el que manda")]
    public async Task The_last_state_of_the_job_is_the_one_that_counts()
    {
        var path = Path.Combine(_directory, "journal.jsonl");
        var store = new JsonlJournalStore(path);

        await store.AppendAsync(
            new JournalEntry(3, "TERM-01", "hash-3", JournalStatus.Failed, 0, "2026-12-01T10:00:00Z", "fallo"),
            CancellationToken.None);
        await store.AppendAsync(
            new JournalEntry(3, "TERM-01", "hash-3", JournalStatus.Printed, 42, "2026-12-01T10:05:00Z", null),
            CancellationToken.None);

        var found = await store.FindAsync(3, CancellationToken.None);

        Assert.NotNull(found);
        Assert.Equal(JournalStatus.Printed, found.Status);
    }

    [Fact(DisplayName = "el journal no guarda ningun token ni ningun secreto")]
    public async Task The_journal_keeps_no_token_and_no_secret()
    {
        var path = Path.Combine(_directory, "journal.jsonl");
        var store = new JsonlJournalStore(path);

        await store.AppendAsync(
            new JournalEntry(5, "TERM-01", "hash-5", JournalStatus.Printed, 10, "2026-12-01T10:00:00Z", null),
            CancellationToken.None);

        var raw = File.ReadAllText(path);

        Assert.DoesNotContain("token", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", raw, StringComparison.OrdinalIgnoreCase);
    }
}
