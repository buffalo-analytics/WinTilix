using System.Runtime.InteropServices;
using System.Text.Json;
using WinTilix.Native;

namespace WinTilix.Agents;

public sealed record AgentInfo(
    string Name, string? Role, AgentRoleKind Kind, string? Status, string? WaitingFor = null)
{
    public bool IsWaiting => AgentStatus.IsWaiting(Status);
}

/// <summary>One entry of the Claude Code session registry (~/.claude/sessions/&lt;pid&gt;.json).</summary>
public sealed record AgentSession(string Name, string? Status, string? WaitingFor);

/// <summary>
/// Finds the Claude Code agent running inside a pane by walking the pane's process tree and
/// matching PIDs against the session registry Claude Code keeps in ~/.claude/sessions.
/// </summary>
public static class AgentLocator
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(2);
    private static readonly object Gate = new();
    private static DateTime _loadedAt = DateTime.MinValue;
    private static Dictionary<int, AgentSession> _sessions = new();
    private static Dictionary<int, List<int>> _children = new();

    public static string SessionsDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "sessions");

    public static AgentInfo? Find(int rootPid)
    {
        Dictionary<int, AgentSession> sessions;
        Dictionary<int, List<int>> children;
        lock (Gate)
        {
            if (DateTime.UtcNow - _loadedAt > CacheTtl)
            {
                _sessions = ReadSessions(SessionsDirectory);
                _children = ReadProcessTree();
                _loadedAt = DateTime.UtcNow;
            }

            sessions = _sessions;
            children = _children;
        }

        var pid = FindSessionPid(rootPid, sessions.ContainsKey, children);
        if (pid is null)
        {
            return null;
        }

        var session = sessions[pid.Value];
        AgentRoleCatalog.Load().TryGetValue(session.Name, out var role);
        return new AgentInfo(
            session.Name, role, AgentRoleCatalog.Classify(role), session.Status, session.WaitingFor);
    }

    /// <summary>Breadth-first search from the root, so the agent nearest the pane's shell wins.</summary>
    public static int? FindSessionPid(
        int rootPid, Func<int, bool> isSession, IReadOnlyDictionary<int, List<int>> children)
    {
        var queue = new Queue<int>([rootPid]);
        var seen = new HashSet<int>();
        while (queue.Count > 0)
        {
            var pid = queue.Dequeue();
            if (!seen.Add(pid))
            {
                continue;
            }

            if (isSession(pid))
            {
                return pid;
            }

            if (children.TryGetValue(pid, out var kids))
            {
                foreach (var kid in kids)
                {
                    queue.Enqueue(kid);
                }
            }
        }

        return null;
    }

    public static Dictionary<int, AgentSession> ReadSessions(string directory)
    {
        var result = new Dictionary<int, AgentSession>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var root = doc.RootElement;
                    if (root.TryGetProperty("pid", out var pid) && pid.TryGetInt32(out var id) &&
                        root.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } n)
                    {
                        result[id] = new AgentSession(
                            n, ReadOptionalString(root, "status"), ReadOptionalString(root, "waitingFor"));
                    }
                }
                catch
                {
                    // A session file can be mid-write or stale; skip it.
                }
            }
        }
        catch
        {
            // No registry directory means no agents.
        }

        return result;
    }

    private static string? ReadOptionalString(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static Dictionary<int, List<int>> ReadProcessTree()
    {
        var children = new Dictionary<int, List<int>>();
        var snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.Th32csSnapProcess, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
        {
            return children;
        }

        try
        {
            var entry = new NativeMethods.ProcessEntry32
            {
                dwSize = (uint)Marshal.SizeOf<NativeMethods.ProcessEntry32>(),
            };
            for (var ok = NativeMethods.Process32FirstW(snapshot, ref entry);
                 ok;
                 ok = NativeMethods.Process32NextW(snapshot, ref entry))
            {
                var parent = (int)entry.th32ParentProcessID;
                if (!children.TryGetValue(parent, out var list))
                {
                    children[parent] = list = [];
                }

                list.Add((int)entry.th32ProcessID);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }

        return children;
    }
}
