namespace Sagaro.Rules.PrBot.Tests.Infrastructure;

/// <summary>Hands out clients over one in-process handler; the base address is never resolved.</summary>
internal sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public static readonly Uri BaseAddress = new("https://api.github.test/");

    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { BaseAddress = BaseAddress };
}
