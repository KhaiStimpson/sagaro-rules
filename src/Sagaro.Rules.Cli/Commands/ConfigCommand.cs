using System.CommandLine;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules config</c>: shows and changes the user store's settings (docs/store.md, "Settings"):
/// <c>~/.sagaro/config.yaml</c>, or with <c>--repo</c> the current repo's <c>~/.sagaro/repos/&lt;key&gt;/config.yaml</c>.
/// </summary>
internal static class ConfigCommand
{
    public static Command Create(CliEnvironment env)
    {
        Command command = new("config", "Show or change your settings (~/.sagaro/config.yaml, or per repo with --repo).");
        Option<string> format = CommandSupport.FormatOption("text", "json");
        command.Options.Add(format);
        command.SetAction((parse, _) => Task.FromResult(Show(env, parse.GetValue(format)!)));

        Argument<string> getKey = new("key") { Description = "e.g. claude.prePr" };
        Command get = new("get", "Print one setting's effective value for the current repo.");
        get.Arguments.Add(getKey);
        get.SetAction((parse, _) => Task.FromResult(Get(env, parse.GetValue(getKey)!)));
        command.Subcommands.Add(get);

        Argument<string> setKey = new("key") { Description = "e.g. claude.prePr" };
        Argument<string> setValue = new("value") { Description = "e.g. blockErrors" };
        Option<bool> setRepo = new("--repo") { Description = "Only for the repo in the current folder." };
        Command set = new("set", "Change a setting.");
        set.Arguments.Add(setKey);
        set.Arguments.Add(setValue);
        set.Options.Add(setRepo);
        set.SetAction((parse, _) => Task.FromResult(Set(env, parse.GetValue(setKey)!, parse.GetValue(setValue), parse.GetValue(setRepo))));
        command.Subcommands.Add(set);

        Argument<string> unsetKey = new("key") { Description = "e.g. claude.prePr" };
        Option<bool> unsetRepo = new("--repo") { Description = "Only for the repo in the current folder." };
        Command unset = new("unset", "Go back to the default (or, with --repo, to your own setting).");
        unset.Arguments.Add(unsetKey);
        unset.Options.Add(unsetRepo);
        unset.SetAction((parse, _) => Task.FromResult(Set(env, parse.GetValue(unsetKey)!, null, parse.GetValue(unsetRepo))));
        command.Subcommands.Add(unset);
        return command;
    }

    private static UserStore? StoreOrError(CliEnvironment env)
    {
        if (env.StoreHome is null)
        {
            env.Error.WriteLine("The user store is off for this run (--no-store or SAGARO_NO_STORE), so there are no settings to read.");
            return null;
        }

        // Settings are readable (and store.enabled can be switched back on) even when the store is disabled in them.
        return new UserStore(env.StoreHome);
    }

    private static int Show(CliEnvironment env, string format)
    {
        if (StoreOrError(env) is not { } store)
        {
            return ExitCodes.UsageError;
        }

        RepoIdentity repo = RepoIdentity.Resolve(env.CurrentDirectory);
        StoreSettings user = store.UserSettings;
        StoreSettings repoSettings = StoreSettings.Parse(UserStore.ReadOrNull(store.Layout.RepoConfigFile(repo.Key)));
        StoreSettings effective = StoreSettings.Merge(user, repoSettings);
        var rows = StoreSettings.Known.Select(s => new
        {
            key = s.Key,
            value = effective.Get(s.Key),
            source = repoSettings.Explicit.ContainsKey(s.Key) ? "repo" : user.Explicit.ContainsKey(s.Key) ? "user" : "default",
            values = s.Values,
            description = s.Description,
        }).ToList();
        if (format == "json")
        {
            CliJson.Write(env.Output, new { store = store.Home, repoKey = repo.Key, settings = rows, problems = effective.Problems });
            return ExitCodes.Ok;
        }

        env.Output.WriteLine($"Settings for {repo.Key} (store: {store.Home}).");
        env.Output.WriteLine();
        foreach (var row in rows)
        {
            env.Output.WriteLine($"  {row.key,-26} {row.value,-13} {(row.source == "default" ? "" : "(" + row.source + ")")}");
        }

        foreach (string problem in effective.Problems)
        {
            env.Error.WriteLine("Warning: " + problem);
        }

        env.Output.WriteLine();
        env.Output.WriteLine("Change one with: sagaro-rules config set <key> <value> [--repo]");
        return ExitCodes.Ok;
    }

    private static int Get(CliEnvironment env, string key)
    {
        if (StoreOrError(env) is not { } store)
        {
            return ExitCodes.UsageError;
        }

        if (StoreSettings.Find(key) is null)
        {
            env.Error.WriteLine($"There's no setting '{key}'. Known settings: {string.Join(", ", StoreSettings.Known.Select(s => s.Key))}.");
            return ExitCodes.UsageError;
        }

        env.Output.WriteLine(store.SettingsFor(RepoIdentity.Resolve(env.CurrentDirectory).Key).Get(key));
        return ExitCodes.Ok;
    }

    private static int Set(CliEnvironment env, string key, string? value, bool forRepo)
    {
        if (StoreOrError(env) is not { } store)
        {
            return ExitCodes.UsageError;
        }

        RepoIdentity? repo = forRepo ? RepoIdentity.Resolve(env.CurrentDirectory) : null;
        if (repo is { KeyKnown: false })
        {
            env.Error.WriteLine(RepoIdentity.UnknownKeyMessage);
            return ExitCodes.Failed;
        }

        string file = repo is null ? store.Layout.ConfigFile : store.Layout.RepoConfigFile(repo.Key);
        string? existing = UserStore.ReadOrNull(file);
        (StoreSettings? changed, string? error) = StoreSettings.Parse(existing).With(key, value);
        if (changed is null)
        {
            env.Error.WriteLine(error);
            return ExitCodes.UsageError;
        }

        // The file is written from its settings, so anything else in it goes: say what.
        IReadOnlyList<string> lost = StoreSettings.LostOnRewrite(existing);
        if (lost.Count > 0)
        {
            env.Error.WriteLine($"Warning: {file} is rewritten from its settings, which drops {(lost.Count == 1 ? "this" : "these")}:");
            foreach (string item in lost)
            {
                env.Error.WriteLine("  " + item);
            }
        }

        UserStore.Write(file, changed.Render());
        if (repo is not null)
        {
            store.Remember(repo);
        }

        string canonical = StoreSettings.Find(key)!.Key;
        env.Output.WriteLine(value is null
            ? $"{canonical} is back to {(repo is null ? "the default" : "your own setting")} ({file})."
            : $"{canonical} is now {changed.Get(canonical)}{(repo is null ? "" : " for " + repo.Key)} ({file}).");
        return ExitCodes.Ok;
    }
}
