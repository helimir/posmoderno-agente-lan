using System.Security.Cryptography;
using PosModerno.Agent.Agent;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Configuration;
using PosModerno.Agent.Journal;
using PosModerno.Agent.Printing;
using PosModerno.Agent.Tests.Fakes;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Agent;

/// <summary>
/// El INTENTO en el journal.
///
/// REGLA que fija este fichero: *el journal registra el INTENTO antes de
/// escribir el papel*.
///
/// El fallo que esto tapa: si el journal se escribe DESPUES del papel, un
/// proceso que muere entre los dos deja el trabajo sin rastro. El lease
/// vence, el barrido lo devuelve a la cola, el agente lo vuelve a recibir, no
/// encuentra nada en el journal y **imprime el mismo ticket otra vez**. Y un
/// ticket duplicado es PEOR que un ticket pendiente: el papel ya salio y
/// nadie puede saber que salio dos veces.
///
/// Y LA REGLA DEL DOMINIO: *"si el trabajo ya se imprimio **o ya se
/// intento**, no lo reimprime"*. El intento cuenta.
///
/// Y AL TERMINAR BIEN, LA ENTRADA PASA A `Printed`: lo que importa es que
/// ANTES de escribir hay una linea que dice "esto ya se toco".
/// </summary>
public sealed class JournalIntentTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "posmoderno-agente-tests",
        Guid.NewGuid().ToString("N"));

    private readonly FakePrintAgentApiClient _api = new();
    private readonly FakePrinterWriterResolver _writers = new();

    public JournalIntentTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact(DisplayName = "el journal deja constancia del intento ANTES de que el escritor reciba los bytes")]
    public async Task The_journal_records_the_attempt_before_the_writer_receives_the_bytes()
    {
        // El journal y el escritor hablan en el mismo registro de hechos: el
        // orden se ve.
        var shared = new List<string>();
        var ordered = new OrderedJournalStore(shared);
        var recording = new FakePrinterWriter { OnWrite = _ => shared.Add("write") };

        _writers.Add("TERM-01", recording);

        var processor = new JobProcessor(
            ordered,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        var outcome = await processor.ProcessAsync(Credentials(), Job(), CancellationToken.None);

        Assert.Equal(JobOutcome.Printed, outcome);

        // El INTENTO va antes que el papel.
        Assert.Equal("append:Attempted", shared[0]);
        Assert.Equal("write", shared[1]);
    }

    [Fact(DisplayName = "un trabajo que ya se intento NO se reimprime: el papel ya habia salido")]
    public async Task A_job_that_was_already_attempted_is_not_printed_again()
    {
        // La MUERTE: el escritor escribe los bytes y DESPUES lanza. El papel
        // salio, y el agente no llego a registrar nada mas.
        var writer = new FakePrinterWriter(new PrintWriteException("el agente se murio"), failAfterWrite: true);
        _writers.Add("TERM-01", writer);

        var journal = new RecordingJournalStore();
        var processor = new JobProcessor(
            journal,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        var job = Job();

        // 1. El primer intento: el papel sale y el agente se muere.
        await processor.ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(1, writer.WriteCount);

        // 2. El servidor devuelve el trabajo (el lease vencio). El journal
        //    dice que ya se toco: NO se reimprime.
        var second = new FakePrinterWriter();
        _writers.Add("TERM-01", second);

        var outcome = await processor.ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.AlreadyAttempted, outcome);
        Assert.Equal(0, second.WriteCount);

        // Y el trabajo se CIERRA, para que el servidor no lo vuelva a ofrecer.
        Assert.NotEmpty(_api.Results);
    }

    [Fact(DisplayName = "un trabajo que ya se intento NO se reimprime aunque el journal no llegara a decir Printed")]
    public async Task A_job_that_was_already_attempted_is_not_printed_again_even_without_the_printed_line()
    {
        // La OTRA MUERTE: el journal falla al escribir la linea de `Printed`.
        // El papel ya salio, y en el journal solo queda la linea del intento.
        var writer = new FakePrinterWriter();
        _writers.Add("TERM-01", writer);

        var journal = new RecordingJournalStore
        {
            Failure = entry => entry.Status == JournalStatus.Printed
                ? new IOException("el journal no pudo escribir la linea de Printed")
                : null,
        };

        var processor = new JobProcessor(
            journal,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        var job = Job();

        await Assert.ThrowsAsync<IOException>(() => processor.ProcessAsync(Credentials(), job, CancellationToken.None));

        Assert.Equal(1, writer.WriteCount);

        // El trabajo vuelve. El journal tiene la linea del INTENTO: no se
        // reimprime.
        var second = new FakePrinterWriter();
        _writers.Add("TERM-01", second);

        var outcome = await processor.ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Equal(JobOutcome.AlreadyAttempted, outcome);
        Assert.Equal(0, second.WriteCount);
    }

    [Fact(DisplayName = "la linea del intento queda en el disco ANTES de que el papel salga")]
    public async Task The_attempt_line_is_on_the_disk_before_the_paper_comes_out()
    {
        // Con el journal de verdad: la linea tiene que estar EN EL DISCO (no
        // solo en memoria) cuando el escritor recibe los bytes.
        var path = Path.Combine(_directory, "journal.jsonl");
        var journal = new JsonlJournalStore(path);

        string? seenAtWriteTime = null;

        var writer = new FakePrinterWriter
        {
            OnWrite = _ => seenAtWriteTime = File.ReadAllText(path),
        };

        _writers.Add("TERM-01", writer);

        var processor = new JobProcessor(
            journal,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        await processor.ProcessAsync(Credentials(), Job(), CancellationToken.None);

        Assert.NotNull(seenAtWriteTime);
        Assert.Contains("\"status\":\"Attempted\"", seenAtWriteTime, StringComparison.Ordinal);
        Assert.DoesNotContain("\"status\":\"Printed\"", seenAtWriteTime, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "al terminar bien, el journal pasa a Printed: el papel salio")]
    public async Task When_it_finishes_well_the_journal_entry_becomes_printed()
    {
        var journal = new RecordingJournalStore();
        var writer = new FakePrinterWriter();
        _writers.Add("TERM-01", writer);

        var processor = new JobProcessor(
            journal,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        var job = Job();

        await processor.ProcessAsync(Credentials(), job, CancellationToken.None);

        Assert.Contains("append:Attempted", journal.Events);
        Assert.Contains("append:Printed", journal.Events);

        // Y el journal de verdad se queda con las DOS lineas: la del intento
        // y la de exito.
        var path = Path.Combine(_directory, "journal.jsonl");
        var real = new JsonlJournalStore(path);
        var processor2 = new JobProcessor(
            real,
            _writers,
            _api,
            Microsoft.Extensions.Options.Options.Create(new AgentOptions()),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<JobProcessor>.Instance);

        await processor2.ProcessAsync(Credentials(), job, CancellationToken.None);

        var lines = File.ReadAllLines(path);

        Assert.Equal(2, lines.Length);
        Assert.Contains("\"status\":\"Attempted\"", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Printed\"", lines[1], StringComparison.Ordinal);

        // Y la ultima entrada manda: la de exito.
        var entry = await real.FindAsync(job.JobId, CancellationToken.None);

        Assert.NotNull(entry);
        Assert.Equal(JournalStatus.Printed, entry.Status);
    }

    private static AgentCredentials Credentials() => new(7, "el-token", "caja-01");

    private static PrintJobDto Job()
    {
        var payload = System.Text.Encoding.UTF8.GetBytes("TICKET");
        var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

        return new PrintJobDto(
            11,
            3,
            "TERM-01",
            Convert.ToBase64String(payload),
            hash,
            1,
            "CP850",
            42);
    }

    /// <summary>
    /// Un journal que deja su registro de hechos en una lista compartida.
    /// </summary>
    private sealed class OrderedJournalStore : IJournalStore
    {
        private readonly List<string> _events;
        private readonly Dictionary<int, JournalEntry> _entries = [];

        public OrderedJournalStore(List<string> events) => _events = events;

        public Task<JournalEntry?> FindAsync(int jobId, CancellationToken cancellationToken) =>
            Task.FromResult(_entries.GetValueOrDefault(jobId));

        public Task AppendAsync(JournalEntry entry, CancellationToken cancellationToken)
        {
            _events.Add("append:" + entry.Status);
            _entries[entry.JobId] = entry;

            return Task.CompletedTask;
        }
    }
}
