using System.Runtime.InteropServices;

internal sealed record DisplayInfo(string Id, int X, int Y, int Width, int Height, bool IsPrimary);

internal static class DisplayManager
{
    private const uint PrimaryDisplayFlag = 1;
    private static readonly object CacheLock = new();
    private static DisplayInfo[]? _cachedDisplays;
    private static DateTime _cacheExpiresAt;

    public static IReadOnlyList<DisplayInfo> GetDisplays()
    {
        lock (CacheLock)
        {
            if (_cachedDisplays is null || DateTime.UtcNow >= _cacheExpiresAt)
            {
                _cachedDisplays = EnumerateDisplays();
                _cacheExpiresAt = DateTime.UtcNow.AddSeconds(1);
            }

            return _cachedDisplays;
        }
    }

    private static DisplayInfo[] EnumerateDisplays()
    {
        var displays = new List<DisplayInfo>();
        MonitorEnumProc callback = delegate (IntPtr monitor, IntPtr deviceContext, ref NativeRect monitorRect, IntPtr data)
        {
            var info = new MonitorInfoEx
            {
                Size = Marshal.SizeOf<MonitorInfoEx>(),
                DeviceName = string.Empty
            };
            if (!GetMonitorInfo(monitor, ref info))
            {
                return true;
            }

            var width = info.Monitor.Right - info.Monitor.Left;
            var height = info.Monitor.Bottom - info.Monitor.Top;
            if (width > 0 && height > 0)
            {
                displays.Add(new DisplayInfo(
                    info.DeviceName,
                    info.Monitor.Left,
                    info.Monitor.Top,
                    width,
                    height,
                    (info.Flags & PrimaryDisplayFlag) != 0));
            }

            return true;
        };

        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero))
        {
            throw new InvalidOperationException("Windows could not enumerate the active displays.");
        }

        return displays.ToArray();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr deviceContext, ref NativeRect monitorRect, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr deviceContext, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);
}
