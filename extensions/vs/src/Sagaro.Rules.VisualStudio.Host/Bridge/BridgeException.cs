using Newtonsoft.Json.Linq;

namespace Sagaro.Rules.VisualStudio.Host.Bridge;

/// <summary>A request failure, sent to the UI as <c>{ type: "response", id, error: { code, message, data? } }</c>.</summary>
public sealed class BridgeException : Exception
{
    /// <summary>JSON-RPC "method not found".</summary>
    public const int MethodNotFound = -32601;

    /// <summary>JSON-RPC "invalid params".</summary>
    public const int InvalidParams = -32602;

    /// <summary>JSON-RPC "internal error".</summary>
    public const int InternalError = -32603;

    /// <summary>LSP "request cancelled".</summary>
    public const int RequestCancelled = -32800;

    /// <summary>The server isn't running (implementation-defined server error range).</summary>
    public const int ServerNotRunning = -32099;

    public BridgeException()
        : this(InternalError, "Something went wrong.")
    {
    }

    public BridgeException(string message)
        : this(InternalError, message)
    {
    }

    public BridgeException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = InternalError;
    }

    public BridgeException(int code, string message, JToken? data = null)
        : base(message)
    {
        Code = code;
        ErrorData = data;
    }

    public int Code { get; }

    /// <summary>The JSON-RPC error's <c>data</c>, passed through (e.g. <c>createRule</c>'s field errors).</summary>
    public JToken? ErrorData { get; }

    public JObject ToErrorJson()
    {
        JObject error = new() { ["code"] = Code, ["message"] = Message };
        if (ErrorData is not null && ErrorData.Type != JTokenType.Null)
        {
            error["data"] = ErrorData.DeepClone();
        }

        return error;
    }
}
