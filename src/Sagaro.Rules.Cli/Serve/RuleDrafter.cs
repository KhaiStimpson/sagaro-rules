using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>Drafts a rule from the user's code: a before/after pair (<c>inferRule</c>) or a selection (<c>generalizeSelection</c>).</summary>
internal sealed class RuleDrafter(WorkspaceSession session)
{
    public async Task<InferRuleResult> InferRuleAsync(InferRuleParams parameters, CancellationToken cancellationToken)
    {
        InferenceContext? context = null;
        if (parameters.Context is { } where)
        {
            await session.WorkspaceAsync(cancellationToken);
            (Document Document, SourceText Text)? located = await LocateAsync(where.Path, cancellationToken);
            if (located is { } found && await found.Document.GetSemanticModelAsync(cancellationToken) is { } model)
            {
                context = new InferenceContext(model, Offset(found.Text, where.Position));
            }
        }

        InferenceResult inferred = RuleInference.Infer(parameters.Before, parameters.After, context);
        if (!inferred.IsSuccess || inferred.Draft is null)
        {
            string field = inferred.Error?.Contains("after", StringComparison.OrdinalIgnoreCase) == true && inferred.Error?.Contains("before", StringComparison.OrdinalIgnoreCase) != true ? "after" : "before";
            return new InferRuleResult { Errors = [new ProtocolError { Message = inferred.Error ?? "Before and after are the same code, so there's no rule to make.", Field = field }] };
        }

        RuleDraftDto draft = ProtocolMapper.FromDraft(inferred.Draft);
        return new InferRuleResult
        {
            Draft = draft,
            Placeholders = [.. inferred.Bindings.Select(b => new InferredPlaceholder
            {
                Name = b.Placeholder,
                Type = b.Type,
                Text = b.Code,
                Before = [.. b.BeforeSpans.Select(Span)],
                After = [.. b.AfterSpans.Select(Span)],
            })],
            Ambiguities = [.. inferred.Ambiguities.Select(a => new AmbiguityDto
            {
                Message = $"{a.Code} appears more than once in Before. Which reading is the rule?",
                Options = [.. a.Alternatives.Select(o => new AmbiguityOption
                {
                    Label = o.Description,
                    Draft = new RuleDraftDto { Title = draft.Title, Message = draft.Message, Severity = draft.Severity, Match = o.Match, Replace = o.Replace, Usings = draft.Usings },
                })],
            })],
            Notes = inferred.Notes.Count == 0 ? null : [.. inferred.Notes],
        };
    }

    public async Task<GeneralizeSelectionResult> GeneralizeSelectionAsync(GeneralizeSelectionParams parameters, CancellationToken cancellationToken)
    {
        await session.WorkspaceAsync(cancellationToken);
        if (await LocateAsync(parameters.Path, cancellationToken) is not { } located)
        {
            return new GeneralizeSelectionResult { Errors = [new ProtocolError { Message = $"{Path.GetFileName(parameters.Path)} isn't in the loaded solution." }] };
        }

        SyntaxNode root = (await located.Document.GetSyntaxRootAsync(cancellationToken))!;
        SemanticModel model = (await located.Document.GetSemanticModelAsync(cancellationToken))!;
        int start = Offset(located.Text, parameters.Range.Start);
        int end = Math.Max(start, Offset(located.Text, parameters.Range.End));
        SyntaxNode covering = root.FindNode(TextSpan.FromBounds(start, end), getInnermostNodeForTie: true);
        string from = $"{Path.GetFileName(parameters.Path)}: {located.Text.ToString(TextSpan.FromBounds(start, end)).Trim()}";
        foreach (SyntaxNode node in covering.AncestorsAndSelf())
        {
            if (node is not (ExpressionSyntax or StatementSyntax or AttributeSyntax) || SelectionGeneralizer.Generalize(node, model, cancellationToken) is not { } pattern)
            {
                if (node is MemberDeclarationSyntax)
                {
                    break;
                }

                continue;
            }

            List<DraftOption> options =
            [
                new DraftOption
                {
                    Label = $"Warn on every {pattern.Display}",
                    Draft = ProtocolMapper.FromDraft(new RuleDraft { Title = $"Don't use {pattern.Display}", Message = $"{pattern.Display} is not allowed here", Match = pattern.Match, CreatedFrom = from }),
                },
            ];
            if (pattern.Symbol is IMethodSymbol method)
            {
                foreach (Wrapper wrapper in WrapperDetector.FindWrappersOf(method, model.Compilation, cancellationToken).Take(1))
                {
                    options.Add(new DraftOption { Label = $"Replace with {wrapper.Replace.Replace("$", "", StringComparison.Ordinal)} everywhere", Draft = ProtocolMapper.FromDraft(wrapper.ToDraft(from)) });
                }
            }

            return new GeneralizeSelectionResult { Draft = options[0].Draft, Display = pattern.Display, Alternatives = options };
        }

        return new GeneralizeSelectionResult
        {
            Errors = [new ProtocolError { Message = "Select a call, a property or field, a 'new', a statement or an attribute: that's what a rule can match." }],
        };
    }

    private async Task<(Document Document, SourceText Text)?> LocateAsync(string path, CancellationToken cancellationToken)
    {
        Solution solution = session.Current.Solution;
        DocumentId? id = solution.GetDocumentIdsWithFilePath(Path.GetFullPath(path)).FirstOrDefault();
        if (id is null || solution.GetDocument(id) is not { } document)
        {
            return null;
        }

        return (document, await document.GetTextAsync(cancellationToken));
    }

    private static TextSpanDto Span(TextSpan span) => new() { Start = span.Start, Length = span.Length };

    private static int Offset(SourceText text, PositionDto position)
    {
        int line = Math.Clamp(position.Line, 0, text.Lines.Count - 1);
        TextLine textLine = text.Lines[line];
        return textLine.Start + Math.Clamp(position.Character, 0, textLine.End - textLine.Start);
    }
}
