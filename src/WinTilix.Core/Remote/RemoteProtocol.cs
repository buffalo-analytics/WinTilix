using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;

namespace WinTilix.Remote;

/// <summary>Exit codes shared by the <c>wintilix</c> command and the app's pipe server.</summary>
public static class RemoteExitCode
{
    public const int Ok = 0;
    public const int Refused = 2;
    public const int NotInPane = 3;
    public const int AppNotRunning = 4;
}

public static class RemoteVerb
{
    public const string TabGet = "tab-get";
    public const string TabRename = "tab-rename";
    public const string Compact = "compact";
}

/// <summary>What the caller asks for. It never names a pane or tab: the server works that out from the caller's process.</summary>
public sealed record RemoteRequest(string Verb, string Argument = "");

public sealed record RemoteResponse(int ExitCode, string Message);

/// <summary>
/// The wire format between <c>wintilix.exe</c> and WinTilix: length-prefixed UTF-8 fields over a
/// local named pipe whose name is scoped to the current user and logon session.
/// </summary>
public static class RemoteProtocol
{
    /// <summary>Set in every pane: the pipe of the WinTilix instance that owns the pane.</summary>
    public const string PipeVariable = "WINTILIX_PIPE";

    /// <summary>Set in every pane: the full path of wintilix.exe.</summary>
    public const string CliVariable = "WINTILIX_CLI";

    public const int MaxFieldBytes = 4096;

    /// <summary>Pipe names start with this; a name from another user or session is not ours.</summary>
    public static string PipeNamePrefix()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        return $"WinTilix.Cli.{identity.User?.Value}.{process.SessionId}.";
    }

    public static string PipeNameFor(int appProcessId) => PipeNamePrefix() + appProcessId;

    /// <summary>
    /// True when the connected pipe is owned by the current user. Checked by hand because
    /// <c>PipeOptions.CurrentUserOnly</c> compares with the token's default owner, which Git Bash
    /// (MSYS) changes, so it refuses every connection made from a bash shell.
    /// </summary>
    public static bool IsOwnedByCurrentUser(PipeStream pipe)
    {
        using var identity = WindowsIdentity.GetCurrent();
        return pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner &&
               owner == identity.User;
    }

    public static Task WriteRequestAsync(Stream stream, RemoteRequest request, CancellationToken token) =>
        WriteFieldsAsync(stream, token, request.Verb, request.Argument);

    public static async Task<RemoteRequest> ReadRequestAsync(Stream stream, CancellationToken token)
    {
        var verb = await ReadFieldAsync(stream, token);
        var argument = await ReadFieldAsync(stream, token);
        return new RemoteRequest(verb, argument);
    }

    public static Task WriteResponseAsync(Stream stream, RemoteResponse response, CancellationToken token) =>
        WriteFieldsAsync(stream, token, response.ExitCode.ToString(), response.Message);

    public static async Task<RemoteResponse> ReadResponseAsync(Stream stream, CancellationToken token)
    {
        var code = await ReadFieldAsync(stream, token);
        var message = await ReadFieldAsync(stream, token);
        return new RemoteResponse(int.TryParse(code, out var exitCode) ? exitCode : RemoteExitCode.Refused, message);
    }

    private static async Task WriteFieldsAsync(Stream stream, CancellationToken token, params string[] fields)
    {
        using var buffer = new MemoryStream();
        var length = new byte[4];
        foreach (var field in fields)
        {
            var bytes = Encoding.UTF8.GetBytes(field);
            if (bytes.Length > MaxFieldBytes)
            {
                throw new InvalidDataException("Field is too long.");
            }

            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            buffer.Write(length);
            buffer.Write(bytes);
        }

        await stream.WriteAsync(buffer.ToArray(), token);
        await stream.FlushAsync(token);
    }

    private static async Task<string> ReadFieldAsync(Stream stream, CancellationToken token)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(await ReadExactlyAsync(stream, 4, token));
        if (length < 0 || length > MaxFieldBytes)
        {
            throw new InvalidDataException("Field length is out of range.");
        }

        return Encoding.UTF8.GetString(await ReadExactlyAsync(stream, length, token));
    }

    private static async Task<byte[]> ReadExactlyAsync(Stream stream, int count, CancellationToken token)
    {
        var bytes = new byte[count];
        await stream.ReadExactlyAsync(bytes, token);
        return bytes;
    }
}
