using System.Net;
using System.Text;
using PosModerno.Agent.Authentication;
using PosModerno.Agent.Transport;

namespace PosModerno.Agent.Tests.Transport;

/// <summary>
/// El CLIENTE HTTP del agente.
///
/// REGLA que fija este fichero: *el contrato con el servidor son sus tests*.
///
/// Los cinco endpoints, las dos cabeceras que van juntas (`Authorization` y
/// `X-Agent-Id`), el secreto de registro en su cabecera, y el `payload_sha256`
/// obligatorio en el resultado.
///
/// Y LA REGLA QUE MAS CUESTA: *un 401 es un token REVOCADO y un 5xx es un
/// fallo del servidor*. No son lo mismo: el primero para el agente, el
/// segundo se reintenta.
/// </summary>
public sealed class PrintAgentApiClientTests
{
    private static readonly AgentCredentials Credentials = new(7, "el-token", "caja-01");

    [Fact(DisplayName = "el registro manda el secreto de una vez en la cabecera X-Registration-Secret")]
    public async Task The_registration_sends_the_one_time_secret_in_its_header()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.Created, """
            {"status":"registered","agent_id":7,"instance_id":"caja-01","replaced":false,"token":"el-token","poll_after_ms":20000}
            """));

        var client = CreateClient(handler);

        var response = await client.RegisterAsync(
            new RegisterRequest("Caja del mostrador", 1, "caja-01"),
            "el-secreto",
            CancellationToken.None);

        Assert.Equal("el-secreto", handler.LastRequest!.Headers.GetValues("X-Registration-Secret").Single());
        Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
        Assert.EndsWith("/api/print-agents/register", handler.LastRequest.RequestUri!.AbsolutePath, StringComparison.Ordinal);

        Assert.Equal("registered", response.Status);
        Assert.Equal(7, response.AgentId);
        Assert.Equal("el-token", response.Token);
        Assert.False(response.Replaced);
    }

    [Fact(DisplayName = "el latido y el long-poll mandan las DOS cabeceras: el token y el agent_id")]
    public async Task The_heartbeat_and_the_long_poll_send_both_headers()
    {
        var handler = new RecordingHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("heartbeat", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, """{"status":"ok","pending_jobs":0,"poll_after_ms":20000}""")
                : Json(HttpStatusCode.OK, """{"jobs":[]}"""));

        var client = CreateClient(handler);

        await client.HeartbeatAsync(Credentials, new HeartbeatRequest([], ["escpos"]), CancellationToken.None);
        await client.GetJobsAsync(Credentials, 20, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);

        foreach (var request in handler.Requests)
        {
            Assert.Equal("Bearer el-token", request.Headers.GetValues("Authorization").Single());
            Assert.Equal("7", request.Headers.GetValues("X-Agent-Id").Single());
        }
    }

    [Fact(DisplayName = "el long-poll pide la espera que le indican y no otra")]
    public async Task The_long_poll_asks_for_the_wait_it_was_given()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, """{"jobs":[]}"""));

        var client = CreateClient(handler);

        await client.GetJobsAsync(Credentials, 20, CancellationToken.None);

        Assert.Equal("?wait=20", handler.LastRequest!.RequestUri!.Query);
    }

    [Fact(DisplayName = "el trabajo llega con sus bytes en base64 y su hash")]
    public async Task The_job_arrives_with_its_bytes_in_base64_and_its_hash()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, """
            {"jobs":[{"job_id":11,"target_id":3,"printer_key":"TERM-01","payload_b64":"G0A=","payload_sha256":"el-hash","copies":1,"charset":"CP850","char_per_line":42}]}
            """));

        var client = CreateClient(handler);

        var response = await client.GetJobsAsync(Credentials, 0, CancellationToken.None);

        var job = Assert.Single(response.Jobs);
        Assert.Equal(11, job.JobId);
        Assert.Equal("TERM-01", job.PrinterKey);
        Assert.Equal("G0A=", job.PayloadB64);
        Assert.Equal("el-hash", job.PayloadSha256);
    }

    [Fact(DisplayName = "el resultado se informa con el hash de los bytes escritos")]
    public async Task The_result_is_reported_with_the_hash_of_the_written_bytes()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, """{"status":"ok","job_status":"printed"}"""));

        var client = CreateClient(handler);

        var response = await client.ReportResultAsync(
            Credentials,
            11,
            new PrintResultRequest("printed", "el-hash"),
            CancellationToken.None);

        Assert.Equal("ok", response.Status);
        Assert.Equal("printed", response.JobStatus);

        var body = handler.Bodies[^1];
        Assert.Contains("\"payload_sha256\":\"el-hash\"", body, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"printed\"", body, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "un fallo se informa con su motivo, y el hash sigue siendo obligatorio")]
    public async Task A_failure_is_reported_with_its_reason()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, """{"status":"ok","job_status":"failed"}"""));

        var client = CreateClient(handler);

        await client.ReportResultAsync(
            Credentials,
            11,
            new PrintResultRequest("failed", "el-hash", "la impresora no responde"),
            CancellationToken.None);

        var body = handler.Bodies[^1];
        Assert.Contains("\"status\":\"failed\"", body, StringComparison.Ordinal);
        Assert.Contains("la impresora no responde", body, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "un 401 es un token REVOCADO: el agente lo distingue y para")]
    public async Task A_401_is_a_revoked_token()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.Unauthorized, """{"errorMsg":"token invalido"}"""));

        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<AgentRevokedException>(
            () => client.HeartbeatAsync(Credentials, new HeartbeatRequest([], []), CancellationToken.None));

        Assert.Contains("token invalido", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "un 5xx no se confunde con un 401: es un fallo del servidor y se reintenta")]
    public async Task A_5xx_is_not_confused_with_a_401()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.ServiceUnavailable, """{"errorMsg":"caido"}"""));

        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<AgentApiException>(
            () => client.HeartbeatAsync(Credentials, new HeartbeatRequest([], []), CancellationToken.None));

        Assert.False(exception is AgentRevokedException);
        Assert.True(exception.IsTransient);
    }

    [Fact(DisplayName = "un 422 es un rechazo del servidor: no se reintenta en bucle")]
    public async Task A_422_is_a_rejection_and_is_not_transient()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.UnprocessableEntity, """{"errorMsg":"bytes distintos"}"""));

        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<AgentApiException>(
            () => client.ReportResultAsync(Credentials, 11, new PrintResultRequest("printed", "otro-hash"), CancellationToken.None));

        Assert.False(exception.IsTransient);
        Assert.Contains("bytes distintos", exception.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "la rotacion manda el token actual y devuelve el token nuevo")]
    public async Task The_rotation_sends_the_current_token_and_returns_the_new_one()
    {
        var handler = new RecordingHandler(_ => Json(HttpStatusCode.OK, """
            {"status":"ok","agent_id":7,"token":"el-token-nuevo","token_valid_until":"2026-12-01T10:05:00Z"}
            """));

        var client = CreateClient(handler);

        var response = await client.RotateAsync(Credentials, CancellationToken.None);

        Assert.Equal("el-token-nuevo", response.Token);
        Assert.Equal(7, response.AgentId);

        var body = handler.Bodies[^1];
        Assert.Contains("\"current_token\":\"el-token\"", body, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "la validacion de certificados NO se desactiva: el cliente no la toca")]
    public void The_certificate_validation_is_never_disabled()
    {
        var handler = PrintAgentHttpClientFactory.CreateHandler();

        Assert.Null(handler.ServerCertificateCustomValidationCallback);
    }

    private static PrintAgentApiClient CreateClient(RecordingHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://pos.ejemplo.com/") });

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

    /// <summary>
    /// Un `HttpMessageHandler` falso: la prueba del transporte NO necesita un
    /// certificado de mentira, ni un servidor, ni una red.
    /// </summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public List<HttpRequestMessage> Requests { get; } = [];

        /// <summary>Los cuerpos enviados: el cliente los descarta al terminar.</summary>
        public List<string> Bodies { get; } = [];

        public HttpRequestMessage? LastRequest => Requests.Count == 0 ? null : Requests[^1];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken));

            return _respond(request);
        }
    }
}
