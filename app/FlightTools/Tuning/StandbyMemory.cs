using System.Runtime.InteropServices;

namespace FlightTools.Tuning;

// Windows' standby list: files it keeps cached in spare RAM in case they are needed again. Clearing it is what
// tools like EmptyStandbyList do. Windows hands this memory to programs on demand anyway, so it mostly helps PCs
// with less RAM, where DCS's big map and texture loads can collide with a full cache.
//
// Reading the size needs no admin rights (Windows performance counters). Clearing needs admin, so it runs in the
// same one-off elevated helper as Cleanup ("FlightTools.exe --cleanup standby <token>"). It frees cache only;
// no program or data is touched.
public static class StandbyMemory
{
    // ---------------------------------------------------------------- size, through the performance counters

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] private static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue value);
    [DllImport("pdh.dll")] private static extern int PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Explicit)]
    private struct CounterValue { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public long Large; }

    private const uint FormatLarge = 0x00000400;

    private static readonly string[] Counters =
    {
        @"\Memory\Standby Cache Core Bytes",
        @"\Memory\Standby Cache Normal Priority Bytes",
        @"\Memory\Standby Cache Reserve Bytes",
    };

    // Standby list size in GB, or null when Windows will not say.
    public static double? StandbyGb()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out var q) != 0) return null;
        try
        {
            var handles = new List<IntPtr>();
            foreach (var c in Counters)
                if (PdhAddEnglishCounter(q, c, IntPtr.Zero, out var h) == 0) handles.Add(h);
            if (handles.Count == 0 || PdhCollectQueryData(q) != 0) return null;
            long total = 0;
            foreach (var h in handles)
                if (PdhGetFormattedCounterValue(h, FormatLarge, IntPtr.Zero, out var v) == 0) total += v.Large;
            return total / 1073741824.0;
        }
        finally { PdhCloseQuery(q); }
    }

    // ---------------------------------------------------------------- clear (elevated helper only)

    [DllImport("ntdll.dll")] private static extern int NtSetSystemInformation(int infoClass, ref int info, int length);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TokenPrivilege state, int length, IntPtr prev, IntPtr prevLength);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivilege { public int Count; public long Luid; public int Attributes; }

    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;

    // Returns null when it worked, otherwise what went wrong.
    public static string? Clear()
    {
        // Admins hold this privilege but it starts switched off; switch it on for this process only.
        if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out var token)) return "could not open the process token";
        try
        {
            if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out var luid)) return "privilege lookup failed";
            var tp = new TokenPrivilege { Count = 1, Luid = luid, Attributes = 0x2 };
            AdjustTokenPrivileges(token, false, ref tp, Marshal.SizeOf<TokenPrivilege>(), IntPtr.Zero, IntPtr.Zero);
            if (Marshal.GetLastWin32Error() != 0) return "Windows did not grant the memory privilege";
        }
        finally { CloseHandle(token); }

        int command = MemoryPurgeStandbyList;
        int status = NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int));
        return status == 0 ? null : $"Windows refused (status 0x{status:X8})";
    }
}
