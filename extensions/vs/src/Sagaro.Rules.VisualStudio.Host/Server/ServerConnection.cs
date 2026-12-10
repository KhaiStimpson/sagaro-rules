using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Sagaro.Rules.VisualStudio.Host.Bridge;
using Sagaro.Rules.VisualStudio.Host.Protocol;
using StreamJsonRpc;

namespace Sagaro.Rules.VisualStudio.Host.Server;

/// <summary>
/// The JSON-RPC 2.0 connection to <c>sagaro-rules serve</c>: LSP <c>Content-Length</c> framing
/// (<see cref="HeaderDelimitedMessageHandler"/>), Newtonsoft camelCase, one params object per call. Request and
/// notification params are passed through as raw JSON, so the extension doesn't mirror every DTO.
/// </summary>
public sealed class ServerConnection : IDisposable
{
    private static readonly MethodInfo OnNotificationMethod =
        typeof(NotificationSink).GetMethod(nameof(NotificationSink.OnNotification))!;

    private readonly JsonRpc _rpc;

    /// <param name="sendingStream">The server's stdin.</param>
    /// <param name="receivingStream">The server's stdout.</param>
    public ServerConnection(Stream sendingStream, Stream receivingStream)
    {
        JsonMessageFormatter formatter = new();
        formatter.JsonSerializer.ContractResolver = new CamelCasePropertyNamesContractResolver();
        formatter.JsonSerializer.NullValueHandling = NullValueHandling.Ignore;
        _rpc = new JsonRpc(new HeaderDelimitedMessageHandler(sendingStream, receivingStream, formatter));

        foreach (string method in ProtocolNames.ServerNotifications)
        {
            NotificationSink sink = new(this, method);
            _rpc.AddLocalRpcMethod(OnNotificationMethod, sink, new JsonRpcMethodAttribute(method) { UseSingleObjectParameterDeserialization = true });
        }

        _rpc.StartListening();
    }

    /// <summary>A server notification: method and params (raw JSON). Raised on a background thread.</summary>
    public event EventHandler<ServerNotificationEventArgs>? NotificationReceived;

    /// <summary>Completes when the connection ends (the server exited or closed stdout).</summary>
    public Task Completion => _rpc.Completion;

    public async Task<InitializeResult> InitializeAsync(InitializeParams parameters, CancellationToken cancellationToken)
    {
        InitializeResult? result = await _rpc
            .InvokeWithParameterObjectAsync<InitializeResult?>(ProtocolNames.Initialize, parameters, cancellationToken)
            .ConfigureAwait(false);
        return result ?? new InitializeResult();
    }

    /// <summary>
    /// Sends a request with the UI's params unchanged and returns the raw result. Cancelling the token sends
    /// <c>$/cancelRequest</c>. Failures become a <see cref="BridgeException"/> carrying the server's code, message and data.
    /// </summary>
    public async Task<JToken?> RequestAsync(string method, JToken? parameters, CancellationToken cancellationToken)
    {
        try
        {
            object? argument = parameters is null || parameters.Type == JTokenType.Null ? null : parameters;
            return await _rpc.InvokeWithParameterObjectAsync<JToken?>(method, argument, cancellationToken).ConfigureAwait(false);
        }
        catch (RemoteInvocationException ex)
        {
            throw new BridgeException(ex.ErrorCode, ex.Message, ErrorDataOf(ex.ErrorData));
        }
        catch (RemoteMethodNotFoundException ex)
        {
            // StreamJsonRpc reports both "method not found" and "invalid params" (-32602) this way; pass the code through.
            throw new BridgeException((int)ex.ErrorCode, ex.Message, ErrorDataOf(ex.ErrorData));
        }
        catch (ConnectionLostException ex)
        {
            throw new BridgeException(BridgeException.ServerNotRunning, "The Sagaro Rules server stopped. " + ex.Message);
        }
        catch (ObjectDisposedException)
        {
            throw new BridgeException(BridgeException.ServerNotRunning, "The Sagaro Rules server isn't running.");
        }
    }

    /// <summary><c>shutdown</c> then <c>exit</c>; gives up quietly after <paramref name="timeout"/> (the caller kills the process).</summary>
    public async Task ShutdownAsync(TimeSpan timeout)
    {
        using CancellationTokenSource cts = new(timeout);
        try
        {
            await _rpc.InvokeWithParameterObjectAsync<JToken?>(ProtocolNames.Shutdown, null, cts.Token).ConfigureAwait(false);
            await _rpc.NotifyAsync(ProtocolNames.Exit).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or RemoteRpcException or ObjectDisposedException or IOException)
        {
            // Unresponsive or already gone: the caller kills the process.
        }
    }

    public void Dispose() => _rpc.Dispose();

    private static JToken? ErrorDataOf(object? data)
    {
        return data switch
        {
            null => null,
            JToken token => token,
            StreamJsonRpc.Protocol.CommonErrorData => null,
            _ => JToken.FromObject(data),
        };
    }

    private void Raise(string method, JToken? parameters) =>
        NotificationReceived?.Invoke(this, new ServerNotificationEventArgs(method, parameters));

    private sealed class NotificationSink(ServerConnection owner, string method)
    {
        public void OnNotification(JToken? parameters) => owner.Raise(method, parameters);
    }
}

/// <summary>A server notification.</summary>
public sealed class ServerNotificationEventArgs(string method, JToken? parameters) : EventArgs
{
    public string Method { get; } = method;

    public JToken? Parameters { get; } = parameters;
}
