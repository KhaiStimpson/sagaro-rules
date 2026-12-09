namespace Sagaro.Rules.Core.Discovery;

/// <summary>
/// A nullable-flow attribute the wrapped API has and the wrapper doesn't, e.g. <c>[NotNullWhen(false)]</c> on
/// <c>IsBlank</c>'s <c>value</c> parameter. Without it, call sites rewritten to the wrapper get nullable warnings.
/// </summary>
public sealed class NullabilityGap(string wrapperName, string? parameterName, string attributeName, string attributeText)
{
    /// <summary>The wrapper method's name, e.g. <c>IsBlank</c>.</summary>
    public string WrapperName { get; } = wrapperName;

    /// <summary>The wrapper parameter that needs the attribute; null for the return value.</summary>
    public string? ParameterName { get; } = parameterName;

    /// <summary>The attribute's short name, e.g. <c>NotNullWhen</c>.</summary>
    public string AttributeName { get; } = attributeName;

    /// <summary>The attribute to copy, e.g. <c>[NotNullWhen(false)]</c> or <c>[return: NotNullIfNotNull("value")]</c>.</summary>
    public string AttributeText { get; } = attributeText;

    /// <summary><c>IsBlank's value parameter</c> or <c>IsBlank's return value</c>.</summary>
    public string Target => ParameterName is null ? $"{WrapperName}'s return value" : $"{WrapperName}'s {ParameterName} parameter";
}
