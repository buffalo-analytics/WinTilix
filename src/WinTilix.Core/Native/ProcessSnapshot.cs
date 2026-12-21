using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinTilix.Native;

/// <summary>A point-in-time view of every process and its parent, from the Toolhelp snapshot.</summary>
public static class ProcessSnapshot
{
    /// <summary>Maps each running process id to its parent process id.</summary>
    public static Dictionary<int, int> ReadParents()
    {
        var parents = new Dictionary<int, int>();
        var snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.Th32csSnapProcess, 0);
        if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
        {
            return parents;
        }

        try
        {
            var entry = new NativeMethods.ProcessEntry32
            {
                dwSize = (uint)Marshal.SizeOf<NativeMethods.ProcessEntry32>(),
            };
            for (var found = NativeMethods.Process32FirstW(snapshot, ref entry);
                 found;
                 found = NativeMethods.Process32NextW(snapshot, ref entry))
            {
                parents[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
            }
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }

        return parents;
    }

    /// <summary>Inverts a parent map into parent id to child ids.</summary>
    public static Dictionary<int, List<int>> ToChildren(IReadOnlyDictionary<int, int> parents)
    {
        var children = new Dictionary<int, List<int>>();
        foreach (var (processId, parentId) in parents)
        {
            if (!children.TryGetValue(parentId, out var list))
            {
                children[parentId] = list = [];
            }

            list.Add(processId);
        }

        return children;
    }

    /// <summary>When the process started, or null when it has exited or cannot be opened.</summary>
    public static DateTime? StartTimeOf(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
