# Cormak.Video — AI Video Generation SDK

Build Text to Video and Image to Video workflows in C# with Cormak. Quote a shot, submit a prompt or starting frame and retrieve an MP4 for product demos and AI filmmaking.

[Cormak](https://cormak.app/) helps small teams launch a site and test demand with product visuals, scheduled content and AI assistants. Use the [AI Video Generator](https://app.cormak.app/video) for clips and the [AI 3D Model Generator](https://cormak.app/features/ai-3d-generator) for assets you can open in the [Free Online 3D Editor](https://app.cormak.app/3d).

[Budget for retakes before queueing clips](https://cormak-group.gitlab.io/#budget) in the Cormak API field guide.

## How do I start with C#?

[Register on Cormak](https://app.cormak.app/?lang=en) via Sign up and verify your email. API access requires Pro, Business or Elite. Create a key in the [API dashboard](https://app.cormak.app/api) and store it as CORMAK_API_KEY on your server. Keep keys and signed URLs out of client apps and logs. If ai_consent_required is true, review [account settings](https://app.cormak.app/settings).

Install in a .NET 8 or newer console project with implicit usings enabled.

```sh
dotnet add package Cormak.Video
```

The sample asks before spending credits and overwrites result.mp4 in the working directory.

```csharp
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
```

## How do I use a product photo?

Replace the input declaration above with the following code. Use an image you have permission to process.

```csharp
var photo = new Image("image/jpeg", await File.ReadAllBytesAsync("product.jpg"));
var input = new Request("Slow orbit around the product", Image: photo);
```

## Frequently asked questions

### Is this a Higgsfield Alternative for AI Filmmaking?

For a short film, preview a shot in the browser, then use this .NET AI Video SDK to run a shot list from your production tool. Use Text to Video for establishing shots and Image to Video for a close-up anchored to a product photo. Assemble the returned MP4 clips in your editing timeline.

### How much does the C# AI Video API cost?

A four-second Veo 3.1 Lite draft at 720p without sound quoted 7 AI credits on December 19, 2026. Budget 35 credits for five takes at that rate. Existing Cormak customers can use their account balance without buying another video subscription. SubmitAsync checks a fresh quote locally. The video endpoint does not guarantee a server-side price ceiling.

[Higgsfield pricing](https://higgsfield.ai/pricing.md) listed Starter at $19 per month for 270 credits on the same date. Each service defines its own credits. Compare the cost of the same shot and API access against your [Cormak plan](https://app.cormak.app/billing) before committing to a batch.

### How can a background worker resume a generation?

Persist the request UUID before submission. Retry an uncertain submission with the same UUID and identical input. Once you have the job ID, use `await client.StatusAsync(jobId)` for one check or `await client.WaitAsync(jobId, TimeSpan.FromMinutes(20), cancellationToken)` to poll. The default is five seconds between checks for up to 15 minutes. Cancellation and timeout stop local polling only. Request status again to refresh a temporary download link.

### What if the API rejects a request?

Inspect ApiException.Status and Code. Check the key on 401, balance on 402 and access or consent on 403. Back off on 429. A failed job or local price limit raises InvalidOperationException. Network errors can raise HttpRequestException. Use ModelsAsync() and the [API reference](https://cormak.app/api/docs) to check supported settings.

## Development

Clone the [GitHub repository](https://github.com/ecabpro-sudo/cormak-video-dotnet). With the .NET 10 SDK, run `dotnet run --project tests` for offline checks or `dotnet run --project example` for the interactive example. The library targets .NET 8 and uses only framework APIs. Licensed under MIT.
