using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Cormak.Video;

public sealed record Image(string MimeType, byte[] Data);
public sealed record Request(string Prompt, string Model = "veo-3.1-lite", int DurationSeconds = 4, string Resolution = "720p", bool Audio = false, string AspectRatio = "16:9", Image? Image = null);
public sealed record Job(string Id, string Status, Result? Output, decimal? Credits);
public sealed record Result(Uri Url, string? MimeType);
public sealed class ApiException(int status, string code) : Exception($"Cormak HTTP {status} ({code})")
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public sealed class Client
{
    private static readonly HttpClient Shared = new(new HttpClientHandler { AllowAutoRedirect = false });
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private readonly HttpClient http;
    private readonly string key;

    public Client(string apiKey, HttpClient? transport = null)
    {
        if (string.IsNullOrEmpty(apiKey) || apiKey.Any(c => c < 33 || c > 126))
            throw new ArgumentException("Invalid API key");
        key = apiKey;
        http = transport ?? Shared;
    }

    private async Task<JsonElement> CallAsync(string path, object? body, CancellationToken ct, Guid? id = null)
    {
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post,
            "https://api.cormak.app/v1/" + path);
        request.Headers.Authorization = new("Bearer", key);
        if (id.HasValue) request.Headers.Add("Idempotency-Key", id.ToString());
        if (body != null) request.Content = JsonContent.Create(body, options: Json);
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        JsonElement data;
        try { data = await response.Content.ReadFromJsonAsync<JsonElement>(Json, ct).ConfigureAwait(false); }
        catch (JsonException) { throw new ApiException((int)response.StatusCode, "invalid_json"); }
        if (data.ValueKind != JsonValueKind.Object)
            throw new ApiException((int)response.StatusCode, "invalid_response");
        if (data.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
            throw new ApiException((int)response.StatusCode,
                error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code)
                && code.ValueKind == JsonValueKind.String ? code.GetString()! : "api_error");
        if (!response.IsSuccessStatusCode) throw new ApiException((int)response.StatusCode, "http_error");
        return data;
    }

    public Task<JsonElement> AccountAsync(CancellationToken ct = default) => CallAsync("account", null, ct);
    public Task<JsonElement> ModelsAsync(CancellationToken ct = default) => CallAsync("models", null, ct);

    public async Task<decimal> QuoteAsync(Request input, CancellationToken ct = default)
    {
        var quote = await CallAsync("quote", new { kind = "video", input.Model, input.DurationSeconds, input.Resolution, input.Audio, input.AspectRatio, input.Prompt }, ct).ConfigureAwait(false);
        if (!quote.TryGetProperty("credits", out var value) || value.ValueKind != JsonValueKind.Number
            || !value.TryGetDecimal(out var price) || price < 0) throw new InvalidDataException("Invalid quote");
        return price;
    }

    public async Task<string> SubmitAsync(Request input, decimal maxCredits, Guid requestId, CancellationToken ct = default)
    {
        if (requestId == Guid.Empty) throw new ArgumentException("Supply a unique request ID");
        var price = await QuoteAsync(input, ct).ConfigureAwait(false);
        if (price > maxCredits) throw new InvalidOperationException("Credit limit exceeded");
        var body = JsonSerializer.SerializeToNode(input, Json)!.AsObject();
        body["request_id"] = requestId;
        var job = await CallAsync("videos", body, ct, requestId).ConfigureAwait(false);
        return Validate(job.GetProperty("id").GetString());
    }

    private static string Validate(string? id) =>
        id != null && Regex.IsMatch(id, @"\A[A-Za-z0-9_-]+\z") ? id : throw new ArgumentException("Invalid job ID");

    public async Task<Job> StatusAsync(string id, CancellationToken ct = default) =>
        (await CallAsync("jobs/" + Validate(id), null, ct).ConfigureAwait(false)).Deserialize<Job>(Json)!;

    public async Task<Result> WaitAsync(string id, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(timeout ?? TimeSpan.FromMinutes(15));
        try
        {
            while (true)
            {
                var job = await StatusAsync(id, timer.Token).ConfigureAwait(false);
                switch (job.Status)
                {
                    case "complete" when job.Output?.Url is { IsAbsoluteUri: true, Scheme: "https" }:
                        return job.Output;
                    case "failed": throw new InvalidOperationException("Generation failed");
                    case "running": await Task.Delay(5000, timer.Token).ConfigureAwait(false); break;
                    default: throw new InvalidDataException("Unexpected status or missing HTTPS result");
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && timer.IsCancellationRequested)
        {
            throw new TimeoutException("Polling timed out. Resume with the same job ID.");
        }
    }
}
