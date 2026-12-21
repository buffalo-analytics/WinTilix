using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using WinTilix.Diagnostics;
using WinTilix.Native;

namespace WinTilix.Remote;

/// <summary>
/// Serves <c>wintilix</c> requests on a named pipe that only the current user can open, and never
/// from the network. Each request is handed over with the client's process id, which the handler
/// uses to find the caller's pane.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly string _pipeName;
    private readonly Func<int, RemoteRequest, Task<RemoteResponse>> _handler;
    private readonly CancellationTokenSource _stopping = new();

    public RemoteServer(string pipeName, Func<int, RemoteRequest, Task<RemoteResponse>> handler)
    {
        _pipeName = pipeName;
        _handler = handler;
    }

    public string PipeName => _pipeName;

    public void Start() => _ = Task.Run(AcceptLoopAsync);

    // The token source is only cancelled, not disposed: requests still in flight link to its token.
    public void Dispose() => _stopping.Cancel();

    private async Task AcceptLoopAsync()
    {
        var token = _stopping.Token;
        while (!token.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = CreateInstance();
            }
            catch (Exception exception)
            {
                DebugLog.Error($"wintilix pipe {_pipeName} could not be created", exception);
                return;
            }

            try
            {
                await pipe.WaitForConnectionAsync(token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
            {
                await pipe.DisposeAsync();
                return;
            }
            catch (IOException exception)
            {
                DebugLog.Warn($"wintilix pipe connection failed: {exception.Message}");
                await pipe.DisposeAsync();
                continue;
            }

            _ = Task.Run(() => ServeAsync(pipe, token));
        }
    }

    private NamedPipeServerStream CreateInstance()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.SetOwner(identity.User!);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return NamedPipeServerStreamAcl.Create(
            _pipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 0,
            outBufferSize: 0,
            security);
    }

    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken stopping)
    {
        await using var _ = pipe;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            if (!NativeMethods.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientProcessId))
            {
                return;
            }

            var request = await RemoteProtocol.ReadRequestAsync(pipe, timeout.Token);
            var response = await _handler((int)clientProcessId, request);
            await RemoteProtocol.WriteResponseAsync(pipe, response, timeout.Token);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
        {
            DebugLog.Warn($"wintilix request dropped: {exception.Message}");
        }
        catch (Exception exception)
        {
            DebugLog.Error("wintilix request failed", exception);
        }
    }
}
