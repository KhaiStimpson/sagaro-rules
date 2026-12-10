using System.Text;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Replay;
using Sagaro.Rules.PrBot.Testing;

Console.OutputEncoding = Encoding.UTF8;
List<string> payloads = [];
string? seed = null;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--seed" && i + 1 < args.Length)
    {
        seed = args[++i];
    }
    else
    {
        payloads.Add(args[i]);
    }
}

if (payloads.Count == 0)
{
    payloads = [PayloadFiles.RuleCommand, PayloadFiles.SuggestionRule, PayloadFiles.MergedPullRequest];
}

List<string> resolved = [];
foreach (string payload in payloads)
{
    string? path = PayloadFiles.Find(payload);
    if (path is null)
    {
        await Console.Error.WriteLineAsync(PayloadFiles.NotFoundMessage(payload));
        return 2;
    }

    resolved.Add(path);
}

FakeGitHubApi github = PayloadFiles.SeededGitHub();
if (seed is not null)
{
    github = new FakeGitHubApi();
    FakeGitHubSeed.Apply(github, File.ReadAllText(seed));
}

await using BotHost bot = await BotHost.StartAsync(github);
ReplayPrinter printer = new(Console.Out);
printer.Header(seed ?? Path.Combine("Payloads", "seed", "contoso-orders.json"));
int step = 0;
foreach (string payload in resolved)
{
    int before = github.Activity.Count;
    string json = PayloadFiles.Read(payload);
    string eventName = PayloadFiles.EventOf(payload);
    printer.Step(++step, Path.GetFileName(payload), eventName, json);

    string deliveryId = Guid.NewGuid().ToString();
    using HttpResponseMessage response = await bot.PostAsync(eventName, json, deliveryId);
    await bot.Queue.WhenIdleAsync(CancellationToken.None);
    string outcome = bot.Queue.Processed.LastOrDefault(p => p.DeliveryId == deliveryId)?.Outcome ?? "(answered directly; nothing queued)";
    printer.Result(response, deliveryId, outcome, [.. github.Activity.Skip(before)]);
}

printer.Footer();
return 0;
