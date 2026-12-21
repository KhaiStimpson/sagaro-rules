using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Engine.Authoring;

/// <summary>Adds a draft to the workspace as a new <c>.sagaro/rules/SRxxxx-slug.yaml</c> AdditionalDocument.</summary>
internal static class RuleDocumentWriter
{
    public static Solution AddRule(Project project, RuleDraft draft, RuleLayer layer)
    {
        string folder = RuleFilePlacement.RulesFolder(project.FilePath, project.Solution.FilePath, layer);
        IEnumerable<string> known = project.Solution.Projects
            .SelectMany(p => p.AdditionalDocuments)
            .Select(d => d.FilePath ?? d.Name)
            .Concat(RuleFilePlacement.FilesOnDisk(folder));
        string id = RuleFilePlacement.NextFreeId(known, layer);
        string fileName = RuleFilePlacement.FileName(id, draft.Title);
        string path = Path.Combine(folder, fileName);

        SourceText text = SourceText.From(RuleFileWriter.Render(id, draft), Encoding.UTF8);
        DocumentId docId = DocumentId.CreateNewId(project.Id, fileName);
        return project.Solution.AddAdditionalDocument(docId, fileName, text, folders: [".sagaro", "rules"], filePath: path);
    }
}
