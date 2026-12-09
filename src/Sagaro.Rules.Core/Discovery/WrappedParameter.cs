using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>A wrapper parameter and the parameter of the wrapped API it is passed straight to.</summary>
public sealed class WrappedParameter(IParameterSymbol wrapperParameter, IParameterSymbol wrappedParameter)
{
    public IParameterSymbol WrapperParameter { get; } = wrapperParameter;

    public IParameterSymbol Parameter { get; } = wrappedParameter;
}
