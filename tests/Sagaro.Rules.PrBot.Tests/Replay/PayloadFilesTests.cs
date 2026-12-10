namespace Sagaro.Rules.PrBot.Tests.Replay;

public sealed class PayloadFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sagaro-prbot-replay-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Given_a_bare_payload_name_When_found_Then_it_resolves_in_the_payloads_folder()
    {
        string? path = PayloadFiles.Find(PayloadFiles.Ping);

        path.ShouldBe(Path.Combine(PayloadFiles.Folder, PayloadFiles.Ping));
    }

    [Fact]
    public void Given_an_absolute_path_to_a_json_file_When_found_Then_it_resolves_to_that_file()
    {
        string file = TempPayload();

        PayloadFiles.Find(file).ShouldBe(file);
    }

    [Fact]
    public void Given_a_path_relative_to_the_base_directory_When_found_Then_it_resolves_to_the_full_path()
    {
        string file = TempPayload();
        string baseDirectory = AppContext.BaseDirectory;
        string relative = Path.GetRelativePath(baseDirectory, file);

        PayloadFiles.Find(relative, baseDirectory).ShouldBe(file);
    }

    [Theory]
    [InlineData("no-such.json")]
    [InlineData("missing/folder/no-such.json")]
    public void Given_a_payload_that_does_not_exist_When_found_Then_there_is_none(string nameOrPath)
    {
        PayloadFiles.Find(nameOrPath).ShouldBeNull();
    }

    [Fact]
    public void Given_a_missing_payload_When_described_Then_one_line_names_it_and_lists_the_available_payloads()
    {
        string message = PayloadFiles.NotFoundMessage("missing/no-such.json");

        message.ShouldBe(
            "No payload named missing/no-such.json. Available: installation.created.json, ping.json, pull_request.closed-merged.json, " +
            "pull_request_review_comment.rule-command.json, pull_request_review_comment.suggestion-rule.json");
    }

    private string TempPayload()
    {
        Directory.CreateDirectory(_folder);
        string file = Path.Combine(_folder, "ping.custom.json");
        File.WriteAllText(file, "{}");
        return file;
    }
}
