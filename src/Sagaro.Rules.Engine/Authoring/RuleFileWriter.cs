using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Sagaro.Rules.Engine.Rules;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Engine.Authoring;

internal sealed class RuleDraft
{
    public string Title { get; set; } = "";
    public string? Message { get; set; }
    public string Severity { get; set; } = "warning";
    public string Match { get; set; } = "";
    public string? Replace { get; set; }
    public List<string> Usings { get; } = new();
    public string? CreatedFrom { get; set; }
}

internal enum RuleLayer { Repo, Project }

/// <summary>Turns a draft into a new <c>.sagaro/rules/SRxxxx-slug.yaml</c> AdditionalDocument.</summary>
internal static class RuleFileWriter
{
    private static readonly Regex IdRegex = new(@"^SR(\d{4})", RegexOptions.IgnoreCase);

    public static Solution AddRule(Project project, RuleDraft draft, RuleLayer layer)
    {
        var folder = RulesFolder(project, layer);
        var id = NextFreeId(project.Solution, folder);
        var fileName = $"{id}-{Slug(draft.Title)}.yaml";
        var path = Path.Combine(folder, fileName);

        var text = SourceText.From(Render(id, draft), Encoding.UTF8);
        var docId = DocumentId.CreateNewId(project.Id, fileName);
        return project.Solution.AddAdditionalDocument(docId, fileName, text, folders: new[] { ".sagaro", "rules" }, filePath: path);
    }

    /// <summary>Repo rules go next to the solution (or the nearest Directory.Build.props); project rules go next to the csproj.</summary>
    public static string RulesFolder(Project project, RuleLayer layer)
    {
        var projectDir = Path.GetDirectoryName(project.FilePath) ?? Directory.GetCurrentDirectory();
        if (layer == RuleLayer.Project) return Path.Combine(projectDir, ".sagaro", "rules");

        var dir = new DirectoryInfo(projectDir);
        for (var d = dir; d is not null; d = d.Parent)
        {
            if (Directory.Exists(Path.Combine(d.FullName, ".sagaro", "rules")) && d.FullName != projectDir) return Path.Combine(d.FullName, ".sagaro", "rules");
            if (File.Exists(Path.Combine(d.FullName, "Directory.Build.props"))) return Path.Combine(d.FullName, ".sagaro", "rules");
        }
        var solutionDir = Path.GetDirectoryName(project.Solution.FilePath);
        return Path.Combine(solutionDir ?? projectDir, ".sagaro", "rules");
    }

    private static string NextFreeId(Solution solution, string folder)
    {
        var used = new HashSet<int>();
        void Note(string? name)
        {
            var m = name is null ? null : IdRegex.Match(Path.GetFileName(name));
            if (m is { Success: true }) used.Add(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        foreach (var p in solution.Projects)
            foreach (var d in p.AdditionalDocuments)
                Note(d.FilePath ?? d.Name);
        try
        {
            if (Directory.Exists(folder))
                foreach (var f in Directory.GetFiles(folder)) Note(f);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        var next = 1;
        while (used.Contains(next)) next++;
        return "SR" + next.ToString("0000", CultureInfo.InvariantCulture);
    }

    internal static string Render(string id, RuleDraft d)
    {
        var sb = new StringBuilder();
        sb.Append("# Created by Sagaro Rules").Append(d.CreatedFrom is null ? "" : " from " + d.CreatedFrom).Append('\n');
        sb.Append("id: ").Append(id).Append('\n');
        sb.Append("title: ").Append(RuleParser.Quote(d.Title)).Append('\n');
        sb.Append("severity: ").Append(d.Severity).Append("            # error | warning | info | hidden\n");
        if (d.Message is not null) sb.Append("message: ").Append(RuleParser.Quote(d.Message)).Append('\n');
        sb.Append("match: ").Append(RuleParser.Quote(d.Match)).Append('\n');
        if (d.Replace is not null) sb.Append("replace: ").Append(RuleParser.Quote(d.Replace)).Append('\n');
        else sb.Append("# replace: \"...\"            # add a replacement to get a code fix\n");
        var usings = d.Usings.Where(u => !string.IsNullOrWhiteSpace(u)).ToList();
        if (usings.Count > 0)
        {
            sb.Append("usings:\n");
            foreach (var u in usings) sb.Append("  - ").Append(u).Append('\n');
        }
        return sb.ToString();
    }

    private static string Slug(string title)
    {
        var sb = new StringBuilder();
        foreach (var c in title.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            if (sb.Length >= 40) break;
        }
        return sb.ToString().Trim('-');
    }
}
