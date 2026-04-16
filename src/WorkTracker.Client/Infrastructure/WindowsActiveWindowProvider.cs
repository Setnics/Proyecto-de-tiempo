using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WorkTracker.Domain;

namespace WorkTracker.Client.Infrastructure;

public sealed class WindowsActiveWindowProvider : IActiveWindowProvider
{
    public ActiveWindowSnapshot GetActiveWindow()
    {
        var handle = GetForegroundWindow();
        if (handle == IntPtr.Zero)
        {
            return new ActiveWindowSnapshot(string.Empty, null, null, DateTimeOffset.UtcNow);
        }

        _ = GetWindowThreadProcessId(handle, out var processId);
        var title = ReadWindowTitle(handle);

        try
        {
            using var process = Process.GetProcessById((int)processId);
            return new ActiveWindowSnapshot(
                $"{process.ProcessName}.exe",
                TryReadExecutablePath(process),
                title,
                DateTimeOffset.UtcNow);
        }
        catch
        {
            return new ActiveWindowSnapshot(string.Empty, null, title, DateTimeOffset.UtcNow);
        }
    }

    private static string? ReadWindowTitle(IntPtr handle)
    {
        var length = GetWindowTextLength(handle);
        if (length <= 0)
        {
            return null;
        }

        var builder = new StringBuilder(length + 1);
        _ = GetWindowText(handle, builder, builder.Capacity);

        return builder.ToString();
    }

    private static string? TryReadExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowTextLength(IntPtr hWnd);
}
