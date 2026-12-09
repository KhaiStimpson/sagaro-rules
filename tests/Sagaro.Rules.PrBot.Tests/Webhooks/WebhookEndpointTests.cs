using System.Net;
using System.Text;
using Sagaro.Rules.PrBot.Tests.Infrastructure;
using Sagaro.Rules.PrBot.Webhooks;

namespace Sagaro.Rules.PrBot.Tests.Webhooks;

public sealed class WebhookEndpointTests
{
    private const string CommentEvent = "pull_request_review_comment";

    [Fact]
    public async Task Given_a_correctly_signed_webhook_When_posted_Then_it_is_accepted_for_processing()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        using HttpResponseMessage response = await bot.SendWebhookAsync(CommentEvent, PayloadFiles.Read(PayloadFiles.RuleCommand));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Given_a_webhook_signed_with_another_secret_When_posted_Then_it_is_rejected_and_not_processed()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());
        string payload = PayloadFiles.Read(PayloadFiles.RuleCommand);

        using HttpResponseMessage response = await bot.SendWebhookAsync(CommentEvent, payload, signature: WebhookSignature.Sign("not-the-secret", Encoding.UTF8.GetBytes(payload)));
        await bot.Queue.WhenIdleAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_webhook_whose_body_was_changed_after_signing_When_posted_Then_it_is_rejected()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());
        string payload = PayloadFiles.Read(PayloadFiles.RuleCommand);

        using HttpResponseMessage response = await bot.SendWebhookAsync(CommentEvent, payload.Replace("warn", "error", StringComparison.Ordinal), signature: BotHost.Sign(payload));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("sha1=0123456789abcdef0123456789abcdef01234567")]
    [InlineData("sha256=zz23456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public async Task Given_a_missing_or_malformed_signature_When_posted_Then_it_is_rejected(string signature)
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        using HttpResponseMessage response = await bot.SendWebhookAsync(CommentEvent, PayloadFiles.Read(PayloadFiles.RuleCommand), signature: signature);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Given_a_delivery_already_processed_When_github_redelivers_it_Then_it_is_ignored()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());
        string payload = PayloadFiles.Read(PayloadFiles.RuleCommand);
        using HttpResponseMessage first = await bot.SendWebhookAsync(CommentEvent, payload, deliveryId: "72d3162e-cc78-11e3-81ab-4c9367dc0958");
        await bot.Queue.WhenIdleAsync(TestContext.Current.CancellationToken);

        using HttpResponseMessage second = await bot.SendWebhookAsync(CommentEvent, payload, deliveryId: "72d3162e-cc78-11e3-81ab-4c9367dc0958");
        await bot.Queue.WhenIdleAsync(TestContext.Current.CancellationToken);

        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await second.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("\"duplicate\"");
        bot.GitHub.OpenedPullRequests().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Given_a_ping_When_posted_Then_the_bot_answers_pong()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        using HttpResponseMessage response = await bot.SendWebhookAsync("ping", PayloadFiles.Read(PayloadFiles.Ping));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("\"pong\"");
    }

    [Fact]
    public async Task Given_an_installation_event_When_delivered_Then_it_is_noted_without_touching_github()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        ProcessedDelivery? outcome = await bot.ReplayAsync("installation", PayloadFiles.Read(PayloadFiles.InstallationCreated));

        outcome.ShouldNotBeNull().Outcome.ShouldBe("Noted the installation change; there is nothing to set up.");
        bot.GitHub.Activity.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_payload_that_is_not_a_review_comment_When_delivered_as_one_Then_it_is_ignored_as_unreadable()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        ProcessedDelivery? outcome = await bot.ReplayAsync(CommentEvent, PayloadFiles.Read(PayloadFiles.Ping));

        outcome.ShouldNotBeNull().Outcome.ShouldBe("Ignored: the payload isn't a GitHub webhook the bot understands.");
    }

    [Fact]
    public async Task Given_a_signed_webhook_without_a_delivery_id_When_posted_Then_it_is_a_bad_request()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());
        string payload = PayloadFiles.Read(PayloadFiles.RuleCommand);
        using HttpRequestMessage request = new(HttpMethod.Post, WebhookEndpoints.WebhookPath) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-GitHub-Event", CommentEvent);
        request.Headers.Add("X-Hub-Signature-256", BotHost.Sign(payload));

        using HttpResponseMessage response = await bot.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Given_a_running_bot_When_its_health_is_checked_Then_it_is_ok()
    {
        await using BotHost bot = await Bot.StartAsync(PayloadFiles.SeededGitHub());

        using HttpResponseMessage response = await bot.Client.GetAsync(new Uri("/healthz", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
