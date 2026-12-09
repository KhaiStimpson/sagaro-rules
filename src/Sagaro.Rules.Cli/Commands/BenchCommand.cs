using System.CommandLine;
using System.Diagnostics;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules bench</c> (hidden): load time, rule set compile time (cold, warm, cached), whole-solution evaluation
/// time and per-document cost, for docs/performance.md.
/// </summary>
internal static class BenchCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string?> rules = new("--rules") { Description = "A folder of rule files to run as repo rules instead of the projects' own." };
        Option<int> iterations = new("--iterations") { Description = "Evaluation passes (the fastest is reported).", DefaultValueFactory = _ => 3 };
        Option<string> format = CommandSupport.FormatOption("text", "json");
        Command command = new("bench", "Measure load, rule compile and evaluation times.") { Hidden = true };
        command.Arguments.Add(path);
        command.Options.Add(rules);
        command.Options.Add(iterations);
        command.Options.Add(format);
        command.SetAction((parse, cancellationToken) => RunAsync(env, parse.GetValue(path), parse.GetValue(rules), Math.Max(1, parse.GetValue(iterations)), parse.GetValue(format)!, cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, string? path, string? rulesFolder, int iterations, string format, CancellationToken cancellationToken)
    {
        Stopwatch load = Stopwatch.StartNew();
        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        load.Stop();
        using (workspace)
        {
            IReadOnlyList<Project> projects = workspace.Projects;
            IReadOnlyList<RuleFile> files = rulesFolder is null
                ? [.. projects.SelectMany(ProjectRules.FilesFor).DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase)]
                : [.. Directory.GetFiles(Path.Combine(env.CurrentDirectory, rulesFolder), "*.yaml").Order(StringComparer.Ordinal)
                    .Select(f => new RuleFile(Path.Combine(workspace.Root, ".sagaro", "rules", Path.GetFileName(f)), File.ReadAllText(f)))];

            Stopwatch cold = Stopwatch.StartNew();
            CompiledRuleSet ruleSet = CompiledRuleSet.Create(files);
            cold.Stop();
            double warmMs = Time(20, () => CompiledRuleSet.Create(files));
            CompiledRuleSetCache.GetOrCreate(files);
            double cachedMs = Time(1000, () => CompiledRuleSetCache.GetOrCreate(files));

            Stopwatch compile = Stopwatch.StartNew();
            foreach (Project project in projects)
            {
                await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
            }

            compile.Stop();
            List<(Document Document, Project Project, SemanticModel Model)> documents = [];
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            Stopwatch models = Stopwatch.StartNew();
            foreach (Project project in projects)
            {
                foreach (Document document in project.Documents)
                {
                    if (document.FilePath is { } p && !SolutionScan.IsGenerated(p) && seen.Add(p) && await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is { } model)
                    {
                        documents.Add((document, project, model));
                    }
                }
            }

            models.Stop();
            double bestTotal = double.MaxValue;
            List<double> perDocument = [];
            Dictionary<string, int> findings = [];
            for (int i = 0; i < iterations; i++)
            {
                List<double> times = [];
                Dictionary<string, int> counts = new(StringComparer.Ordinal);
                Stopwatch total = Stopwatch.StartNew();
                foreach ((Document document, Project project, SemanticModel model) in documents)
                {
                    long start = Stopwatch.GetTimestamp();
                    foreach (RuleFinding finding in RuleEvaluator.Analyze(ruleSet, model.SyntaxTree, model, project.AssemblyName, document.FilePath, cancellationToken))
                    {
                        counts[finding.Rule.Id] = counts.GetValueOrDefault(finding.Rule.Id) + 1;
                    }

                    times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }

                total.Stop();
                if (total.Elapsed.TotalMilliseconds < bestTotal)
                {
                    bestTotal = total.Elapsed.TotalMilliseconds;
                    perDocument = times;
                    findings = counts;
                }
            }

            perDocument.Sort();
            BenchResult result = new(
                Path.GetFileName(workspace.TargetPath),
                projects.Count,
                documents.Count,
                files.Count,
                ruleSet.Rules.Length,
                ruleSet.Errors.Where(e => !e.IsWarning).Select(e => $"{Path.GetFileName(e.Path)}: {e.Message}").ToList(),
                load.Elapsed.TotalMilliseconds,
                cold.Elapsed.TotalMilliseconds,
                warmMs,
                cachedMs,
                compile.Elapsed.TotalMilliseconds,
                models.Elapsed.TotalMilliseconds,
                bestTotal,
                perDocument.Count == 0 ? 0 : perDocument.Average(),
                Percentile(perDocument, 0.5),
                Percentile(perDocument, 0.95),
                perDocument.Count == 0 ? 0 : perDocument[^1],
                findings.Values.Sum(),
                findings.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value));
            if (format == "json")
            {
                CliJson.Write(env.Output, result);
            }
            else
            {
                WriteText(env.Output, result);
            }

            return ExitCodes.Ok;
        }
    }

    private static void WriteText(TextWriter o, BenchResult r)
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        o.WriteLine(string.Format(c, "{0}: {1} projects, {2} documents, {3} rules ({4} rule files).", r.Workspace, r.Projects, r.Documents, r.Rules, r.RuleFiles));
        o.WriteLine(string.Format(c, "  load (MSBuildWorkspace)          {0,10:N0} ms", r.LoadMs));
        o.WriteLine(string.Format(c, "  rule set compile, cold           {0,10:N2} ms", r.CompileColdMs));
        o.WriteLine(string.Format(c, "  rule set compile, warm           {0,10:N3} ms", r.CompileWarmMs));
        o.WriteLine(string.Format(c, "  rule set from cache (hash hit)   {0,10:N3} ms", r.CompileCachedMs));
        o.WriteLine(string.Format(c, "  compile all projects             {0,10:N0} ms", r.CompilationsMs));
        o.WriteLine(string.Format(c, "  semantic models                  {0,10:N0} ms", r.SemanticModelsMs));
        o.WriteLine(string.Format(c, "  evaluate all rules, all docs     {0,10:N1} ms", r.EvaluationMs));
        o.WriteLine(string.Format(c, "  per document: mean {0:N3} ms, median {1:N3} ms, p95 {2:N3} ms, max {3:N2} ms", r.PerDocumentMeanMs, r.PerDocumentMedianMs, r.PerDocumentP95Ms, r.PerDocumentMaxMs));
        o.WriteLine(string.Format(c, "  findings: {0} ({1})", r.Findings, string.Join(", ", r.FindingsByRule.Select(kv => $"{kv.Key} {kv.Value}"))));
        foreach (string error in r.RuleErrors)
        {
            o.WriteLine("  rule not compiled: " + error);
        }
    }

    private static double Time(int repetitions, Action action)
    {
        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 0; i < repetitions; i++)
        {
            action();
        }

        return watch.Elapsed.TotalMilliseconds / repetitions;
    }

    private static double Percentile(List<double> sorted, double p) =>
        sorted.Count == 0 ? 0 : sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private sealed record BenchResult(
        string Workspace,
        int Projects,
        int Documents,
        int RuleFiles,
        int Rules,
        IReadOnlyList<string> RuleErrors,
        double LoadMs,
        double CompileColdMs,
        double CompileWarmMs,
        double CompileCachedMs,
        double CompilationsMs,
        double SemanticModelsMs,
        double EvaluationMs,
        double PerDocumentMeanMs,
        double PerDocumentMedianMs,
        double PerDocumentP95Ms,
        double PerDocumentMaxMs,
        int Findings,
        IReadOnlyDictionary<string, int> FindingsByRule);
}
