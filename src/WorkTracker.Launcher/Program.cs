using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;

namespace WorkTracker.Launcher;

internal static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint hWnd, string text, string caption, uint type);

    private static readonly Uri ApiHealthUri = new("http://localhost:5000/");
    private const uint MessageBoxIconError = 0x10;

    [STAThread]
    private static async Task Main()
    {
        var launcherDirectory = AppContext.BaseDirectory;
        var repositoryRoot = Path.GetFullPath(Path.Combine(launcherDirectory, ".."));

        var localDotnetPath = Path.Combine(repositoryRoot, ".dotnet", "dotnet.exe");
        var localApiDllPath = Path.Combine(
            repositoryRoot,
            "src",
            "WorkTracker.Api",
            "bin",
            "Debug",
            "net10.0",
            "WorkTracker.Api.dll");
        var fallbackApiExecutablePath = Path.Combine(launcherDirectory, "WorkTracker.Api.exe");
        var clientExecutablePath = Path.Combine(launcherDirectory, "WorkTracker.Client.exe");

        if (!File.Exists(clientExecutablePath))
        {
            ShowError($"No se encontro WorkTracker.Client.exe en:{Environment.NewLine}{launcherDirectory}");
            return;
        }

        Process? apiProcess = null;

        try
        {
            apiProcess = StartApiProcess(
                launcherDirectory,
                localDotnetPath,
                localApiDllPath,
                fallbackApiExecutablePath);

            if (apiProcess is null)
            {
                ShowError("No se pudo iniciar la API.");
                return;
            }

            if (!await WaitForApiReadyAsync())
            {
                ShowError("La API no inicio a tiempo en http://localhost:5000.");
                return;
            }

            var clientStartInfo = new ProcessStartInfo(clientExecutablePath)
            {
                UseShellExecute = true,
                WorkingDirectory = launcherDirectory
            };

            using var clientProcess = Process.Start(clientStartInfo);
            if (clientProcess is null)
            {
                ShowError("No se pudo iniciar WorkTracker.Client.exe.");
                return;
            }

            await clientProcess.WaitForExitAsync();
        }
        finally
        {
            KillSafely(apiProcess);
        }
    }

    private static Process? StartApiProcess(
        string launcherDirectory,
        string localDotnetPath,
        string localApiDllPath,
        string fallbackApiExecutablePath)
    {
        if (File.Exists(localDotnetPath) && File.Exists(localApiDllPath))
        {
            var startInfo = new ProcessStartInfo(localDotnetPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(localApiDllPath)!
            };
            startInfo.ArgumentList.Add(localApiDllPath);
            return Process.Start(startInfo);
        }

        if (File.Exists(fallbackApiExecutablePath))
        {
            var startInfo = new ProcessStartInfo(fallbackApiExecutablePath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = launcherDirectory
            };
            return Process.Start(startInfo);
        }

        ShowError(
            "No se encontro una API utilizable." +
            $"{Environment.NewLine}Compila la solucion o usa dist\\WorkTracker.Local.cmd.");
        return null;
    }

    private static async Task<bool> WaitForApiReadyAsync()
    {
        using var httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(2)
        };

        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                using var response = await httpClient.GetAsync(ApiHealthUri);
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
            }
            catch
            {
            }

            await Task.Delay(500);
        }

        return false;
    }

    private static void KillSafely(Process? process)
    {
        try
        {
            if (process is not null && !process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    private static void ShowError(string message)
    {
        MessageBox(nint.Zero, message, "WorkTracker - Error de inicio", MessageBoxIconError);
    }
}
