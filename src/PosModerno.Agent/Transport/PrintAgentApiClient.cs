using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PosModerno.Agent.Authentication;

namespace PosModerno.Agent.Transport;

/// <summary>
/// El cliente HTTP del agente, contra los CINCO endpoints del servidor.
///
/// REGLA que fija esta clase: *las cabeceras de autenticacion son DOS y van
/// juntas*.
///
/// `Authorization: Bearer <token>` y `X-Agent-Id: <agent_id>`. El servidor
/// fuerza que las dos digan lo mismo: un token de la tienda A no imprime en
/// la tienda B, y la tienda sale del `agent_id`, nunca del cuerpo.
///
/// Y EL REGISTRO es el unico endpoint publico: por eso exige el secreto de
/// registro de la tienda en `X-Registration-Secret`, y por eso el secreto no
/// se guarda en ningun sitio.
/// </summary>
public sealed class PrintAgentApiClient : IPrintAgentApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly Uri _apiRoot;

    /// <summary>
    /// Crea el cliente sobre la URL base del servidor.
    /// </summary>
    /// <param name="httpClient">El cliente HTTP. Su `BaseAddress` es la raiz del servidor.</param>
    public PrintAgentApiClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _httpClient = httpClient;
        _apiRoot = BuildApiRoot(httpClient.BaseAddress);
    }

    /// <inheritdoc />
    public async Task<RegisterResponse> RegisterAsync(
        RegisterRequest request,
        string registrationSecret,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(registrationSecret);

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(_apiRoot, "print-agents/register"))
        {
            Content = JsonBody(request),
        };

        // El secreto de UN SOLO USO: va en su cabecera y no se guarda.
        message.Headers.Add("X-Registration-Secret", registrationSecret);

        using var response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);

        return await ReadAsync<RegisterResponse>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<HeartbeatResponse> HeartbeatAsync(
        AgentCredentials credentials,
        HeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(_apiRoot, "print-agents/heartbeat"))
        {
            Content = JsonBody(request),
        };

        Authenticate(message, credentials);

        using var response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);

        return await ReadAsync<HeartbeatResponse>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<JobsResponse> GetJobsAsync(
        AgentCredentials credentials,
        int waitSeconds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var wait = Math.Clamp(waitSeconds, 0, 30);
        var uri = new Uri(_apiRoot, $"print-agents/jobs?wait={wait}");

        using var message = new HttpRequestMessage(HttpMethod.Get, uri);

        Authenticate(message, credentials);

        using var response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);

        return await ReadAsync<JobsResponse>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<PrintResultResponse> ReportResultAsync(
        AgentCredentials credentials,
        int jobId,
        PrintResultRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(request);

        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(_apiRoot, $"print-jobs/{jobId}/result"))
        {
            Content = JsonBody(request),
        };

        Authenticate(message, credentials);

        using var response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);

        return await ReadAsync<PrintResultResponse>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<RotateResponse> RotateAsync(
        AgentCredentials credentials,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(_apiRoot, "print-agents/rotate"))
        {
            Content = JsonBody(new RotateRequest(credentials.Token)),
        };

        Authenticate(message, credentials);

        using var response = await _httpClient.SendAsync(message, cancellationToken).ConfigureAwait(false);

        return await ReadAsync<RotateResponse>(response, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Las DOS cabeceras de autenticacion, siempre juntas.
    /// </summary>
    private static void Authenticate(HttpRequestMessage message, AgentCredentials credentials)
    {
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.Token);
        message.Headers.Add("X-Agent-Id", credentials.AgentId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static HttpContent JsonBody(object body) =>
        new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");

    /// <summary>
    /// La raiz de la API: la URL del servidor mas `/api`.
    /// </summary>
    private static Uri BuildApiRoot(Uri? baseAddress)
    {
        if (baseAddress is null || !baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException(
                "El cliente HTTP necesita una direccion base absoluta del servidor.",
                nameof(baseAddress));
        }

        var root = baseAddress.AbsoluteUri.TrimEnd('/');

        return new Uri(root + "/api/");
    }

    /// <summary>
    /// Lee la respuesta y traduce los fallos.
    /// </summary>
    /// <remarks>
    /// EL 401 ES "REVOCADO" Y EL 5xx NO: son decisiones distintas y el
    /// agente las trata distinto. Un 5xx se reintenta; un 401 para el agente.
    /// </remarks>
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw Translate(response.StatusCode, body);
        }

        var value = JsonSerializer.Deserialize<T>(body, JsonOptions);

        if (value is null)
        {
            throw new AgentApiException(
                "El servidor contesto con una respuesta que no se entiende.",
                response.StatusCode,
                isTransient: false);
        }

        return value;
    }

    /// <summary>
    /// Traduce un estado HTTP en la excepcion que el agente entiende.
    /// </summary>
    private static AgentApiException Translate(System.Net.HttpStatusCode statusCode, string body)
    {
        var message = ExtractErrorMessage(body) ?? $"El servidor contesto {(int)statusCode}.";

        return statusCode switch
        {
            System.Net.HttpStatusCode.Unauthorized => new AgentRevokedException(message),
            System.Net.HttpStatusCode.Forbidden => new AgentForbiddenException(message),
            System.Net.HttpStatusCode.UnprocessableEntity =>
                new AgentApiException(message, statusCode, isTransient: false),
            _ => new AgentApiException(message, statusCode, isTransient: (int)statusCode >= 500),
        };
    }

    /// <summary>
    /// El `errorMsg` del servidor, si lo hay.
    /// </summary>
    private static string? ExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("errorMsg", out var error) &&
                error.ValueKind == JsonValueKind.String)
            {
                return error.GetString();
            }
        }
        catch (JsonException)
        {
            // El servidor no contesto un JSON: se devuelve el cuerpo tal cual.
        }

        return body.Length <= 512 ? body : body[..512];
    }

    /// <summary>
    /// El cuerpo de la rotacion: el token actual, para que el servidor sepa
    /// que el que rota es el dueño del token.
    /// </summary>
    private sealed record RotateRequest(
        [property: System.Text.Json.Serialization.JsonPropertyName("current_token")] string CurrentToken);
}
