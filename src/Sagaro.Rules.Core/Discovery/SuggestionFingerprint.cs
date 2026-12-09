using System.Security.Cryptography;
using System.Text;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// Suggestion ids: <c>&lt;kind&gt;-&lt;16 hex&gt;</c>, a SHA-256 of the kind and the facts that identify the finding
/// (symbols, forms, project and namespace), never counts or locations. The analyzer and the CLI share these,
/// so a dismissal in <c>.sagaro/dismissed.yaml</c> applies to both.
/// </summary>
public static class SuggestionFingerprint
{
    public static string Create(SuggestionKind kind, params string[] facts)
    {
        string slug = Slug(kind);
        using SHA256 sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(slug + "\n" + string.Join("\n", facts)));
        StringBuilder sb = new(slug.Length + 17);
        sb.Append(slug).Append('-');
        for (int i = 0; i < 8; i++)
        {
            sb.Append(hash[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    public static string ForUnusedWrapper(Wrapper wrapper) => Create(SuggestionKind.UnusedWrapper, WrapperFacts(wrapper));

    public static string ForWrapperNullability(Wrapper wrapper) => Create(SuggestionKind.WrapperNullability, WrapperFacts(wrapper));

    /// <summary><c>unused-wrapper</c>, <c>wrapper-nullability</c>, <c>inconsistency</c>, <c>layer-leak</c>.</summary>
    public static string Slug(SuggestionKind kind) => kind switch
    {
        SuggestionKind.UnusedWrapper => "unused-wrapper",
        SuggestionKind.WrapperNullability => "wrapper-nullability",
        SuggestionKind.Inconsistency => "inconsistency",
        SuggestionKind.LayerLeak => "layer-leak",
        _ => "suggestion",
    };

    private static string[] WrapperFacts(Wrapper wrapper) =>
    [
        WrapperDetector.SymbolKey(wrapper.WrapperMethod) ?? wrapper.WrapperMethod.ToDisplayString(),
        WrapperDetector.SymbolKey(wrapper.Wrapped) ?? wrapper.Wrapped.ToDisplayString(),
        wrapper.Negated ? "negated" : "direct",
    ];
}
