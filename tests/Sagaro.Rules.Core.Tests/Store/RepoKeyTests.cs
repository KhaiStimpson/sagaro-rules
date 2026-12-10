using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Core.Tests.Store;

public sealed class RepoKeyTests
{
    [Theory]
    [InlineData("git@github.com:Owner/Repo.git", "github.com/owner/repo")]
    [InlineData("https://github.com/owner/repo", "github.com/owner/repo")]
    [InlineData("https://github.com/owner/repo.git/", "github.com/owner/repo")]
    [InlineData("https://user:token@github.com/Owner/Repo.git", "github.com/owner/repo")]
    [InlineData("ssh://git@github.com:22/Owner/Repo", "github.com/owner/repo")]
    [InlineData("https://dev.azure.com/org/proj/_git/repo", "dev.azure.com/org/proj/_git/repo")]
    [InlineData("git@gitlab.example.com:group/sub/repo.git", "gitlab.example.com/group/sub/repo")]
    public void Given_a_remote_url_When_normalized_Then_every_spelling_gives_one_key(string url, string expected)
    {
        RepoKey.FromRemoteUrl(url).ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData(@"C:\src\repo")]
    [InlineData("../other")]
    [InlineData("https://github.com")]
    public void Given_no_usable_remote_When_normalized_Then_there_is_no_key(string? url)
    {
        RepoKey.FromRemoteUrl(url).ShouldBeNull();
    }

    [Fact]
    public void Given_a_root_path_When_keyed_locally_Then_slashes_and_case_dont_matter()
    {
        string key = RepoKey.ForLocalPath(@"C:\Src\Shop\");

        key.ShouldStartWith("local/");
        key.Length.ShouldBe("local/".Length + 16);
        RepoKey.ForLocalPath("c:/src/shop").ShouldBe(key);
        RepoKey.IsValid(key).ShouldBeTrue();
    }

    [Theory]
    [InlineData("github.com/owner/repo", true)]
    [InlineData("github.com/../etc", false)]
    [InlineData("github.com//repo", false)]
    [InlineData("C:/x", false)]
    public void Given_a_key_When_validated_Then_only_safe_relative_paths_pass(string key, bool expected) => RepoKey.IsValid(key).ShouldBe(expected);
}
