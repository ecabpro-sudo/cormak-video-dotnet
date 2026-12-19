using Cormak.Video;

var client = new Client(Environment.GetEnvironmentVariable("CORMAK_API_KEY")
    ?? throw new InvalidOperationException("Set CORMAK_API_KEY"));
var account = await client.AccountAsync();
Console.WriteLine(account.GetProperty("ai_credits"));
var input = new Request("A red scarf lifts in the wind, slow dolly forward");
var price = await client.QuoteAsync(input);
Console.WriteLine($"Spend up to {price} AI credits? Type yes to submit.");
if (Console.ReadLine() != "yes") return;

var requestId = Guid.NewGuid();
Console.WriteLine(requestId);
var jobId = await client.SubmitAsync(input, price, requestId);
Console.WriteLine(jobId);
var result = await client.WaitAsync(jobId);
using var download = new HttpClient();
using var stream = await download.GetStreamAsync(result.Url);
await using var file = File.Create("result.mp4");
await stream.CopyToAsync(file);
