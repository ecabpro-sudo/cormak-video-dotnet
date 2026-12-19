using Cormak.Video;
using System.Text.Json;

var input = new Request("A red ceramic mug");
if (args.Contains("--live"))
{
    var key = Environment.GetEnvironmentVariable("CORMAK_API_KEY")!;
    var live = new Client(key);
    (await live.AccountAsync()).GetProperty("ai_credits");
    await live.ModelsAsync();
    Console.WriteLine(await live.QuoteAsync(input));
    try { await new Client("ck_live_" + new string('0',64)).AccountAsync(); throw new Exception(); }
    catch (ApiException e) when (e.Status == 401) {}
    using var http = new HttpClient();
    http.DefaultRequestHeaders.Authorization = new("Bearer", key);
    var jobs = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync("https://api.cormak.app/v1/jobs?limit=100"));
    var job = jobs.GetProperty("data").EnumerateArray().First(j => j.GetProperty("kind").GetString() == "video" && j.GetProperty("status").GetString() == "complete");
    var result = await live.WaitAsync(job.GetProperty("id").GetString()!);
    using var reader = new HttpClient();
    using var stream = await reader.GetStreamAsync(result.Url);
    var header = new byte[12];
    await stream.ReadExactlyAsync(header);
    Console.WriteLine(Convert.ToHexString(header));
}
var client = new Client("test", new HttpClient(new Fake()));
var uuid = Guid.NewGuid();
try { await client.SubmitAsync(input, 1, uuid); throw new Exception(); }
catch (InvalidOperationException) {}
if (await client.SubmitAsync(input, 2, uuid) != "ok") throw new Exception();
if ((await client.WaitAsync("ok")).Url.Host != "example.org") throw new Exception();
try { await client.StatusAsync("../"); throw new Exception(); }
catch (ArgumentException) {}
try { await client.WaitAsync("bad"); throw new Exception(); }
catch (InvalidOperationException) {}
try { await client.AccountAsync(); throw new Exception(); }
catch (ApiException e) when (e.Status == 401 && e.Code == "invalid_key") {}
try { await client.WaitAsync("slow", TimeSpan.FromMilliseconds(50)); throw new Exception(); }
catch (TimeoutException) {}
Console.WriteLine("Offline checks passed");

class Fake : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        if (req.Headers.Authorization?.ToString() != "Bearer test") throw new Exception();
        var path = req.RequestUri!.AbsolutePath;
        if (path == "/v1/videos")
        {
            var body = JsonSerializer.Deserialize<JsonElement>(await req.Content!.ReadAsStringAsync(ct));
            if (body.GetProperty("request_id").GetString() != req.Headers.GetValues("Idempotency-Key").Single()) throw new Exception();
        }
        var json = path switch
        {
            "/v1/quote" => """{"credits":2}""",
            "/v1/videos" => """{"id":"ok"}""",
            "/v1/jobs/ok" => """{"status":"complete","output":{"url":"https://example.org/file"}}""",
            "/v1/jobs/bad" => """{"status":"failed"}""",
            "/v1/jobs/slow" => """{"status":"running"}""",
            "/v1/account" => """{"error":{"code":"invalid_key"}}""",
            _ => throw new Exception()
        };
        return new HttpResponseMessage(path == "/v1/account" ? System.Net.HttpStatusCode.Unauthorized : System.Net.HttpStatusCode.OK)
        { Content = new StringContent(json) };
    }
}
