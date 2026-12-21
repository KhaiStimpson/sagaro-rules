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
    [InlineData("https://u:ab/cd@github.com/Owner/Repo", "github.com/owner/repo")]
    [InlineData("https://github.com/owner/repo@v2", "github.com/owner/repov2")]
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
    [InlineData("https://h/.%./.%./")]
    [InlineData("https://../owner/repo")]
    [InlineData("https://.%./owner/repo")]
    [InlineData("git@..:owner/repo")]
    public void Given_no_usable_remote_When_normalized_Then_there_is_no_key(string? url)
    {
        RepoKey.FromRemoteUrl(url).ShouldBeNull();
    }

    [Theory]
    [InlineData("https://h/.%./.%./tmp/x")]
    [InlineData("https://h/a/.%./b")]
    [InlineData("https://h/..%/repo")]
    [InlineData("ssh://git@./owner/repo")]
    [InlineData("https://h/~/repo")]
    public void Given_a_hostile_remote_When_normalized_Then_the_key_is_null_or_a_safe_relative_path(string url)
    {
        string? key = RepoKey.FromRemoteUrl(url);

        if (key is not null)
        {
            RepoKey.IsValid(key).ShouldBeTrue();
            key.Split('/').ShouldNotContain("..");
            key.Split('/').ShouldNotContain(".");
        }
    }

    [Fact]
    public void Given_a_root_path_When_keyed_locally_Then_slashes_and_case_dont_matter()
    {
        string key = RepoKey.ForLocalPath(@"C:\Src\Shop\");

        // A literal on purpose: a different hash orphans the user's store folder for that repo.
        key.ShouldBe("local/eb6d15b92855f1f4");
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
