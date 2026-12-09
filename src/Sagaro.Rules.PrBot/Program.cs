using Sagaro.Rules.PrBot;

WebApplication app = PrBotApp.Build(PrBotApp.CreateBuilder(args));
await app.RunAsync();
