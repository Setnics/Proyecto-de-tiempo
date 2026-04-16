using System.IO;
using Microsoft.Win32;

namespace WorkTracker.Client.Services;

/// <summary>
/// Busca aplicaciones instaladas en el registro de Windows y en los procesos activos.
/// No depende de ninguna UI; devuelve DTOs planos.
/// </summary>
public sealed class InstalledApplicationFinder
{
    private static readonly string[] RegistryPaths =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    ];

    /// <summary>
    /// Busca apps instaladas cuyo DisplayName contenga <paramref name="query"/> (case-insensitive).
    /// También incluye los procesos actualmente en ejecución en el sistema.
    /// </summary>
    public IReadOnlyList<InstalledAppInfo> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
        {
            return [];
        }

        var normalized = query.Trim();
        var found = new Dictionary<string, InstalledAppInfo>(StringComparer.OrdinalIgnoreCase);

        CollectFromRegistry(normalized, found);
        CollectFromRunningProcesses(normalized, found);

        return found.Values
            .OrderBy(a => a.DisplayName)
            .ToArray();
    }

    private static void CollectFromRegistry(string query, Dictionary<string, InstalledAppInfo> found)
    {
        var hives = new[] { Registry.LocalMachine, Registry.CurrentUser };
        foreach (var hive in hives)
        {
            foreach (var regPath in RegistryPaths)
            {
                using var uninstallKey = hive.OpenSubKey(regPath);
                if (uninstallKey is null) continue;

                foreach (var subKeyName in uninstallKey.GetSubKeyNames())
                {
                    using var appKey = uninstallKey.OpenSubKey(subKeyName);
                    if (appKey is null) continue;

                    var displayName = appKey.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(displayName)) continue;
                    if (!displayName.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;

                    // Intenta extraer el exe del icono de desinstalación o del path de instalación
                    var processName = ExtractProcessName(appKey);
                    if (processName is null) continue;

                    if (!found.ContainsKey(processName))
                    {
                        var exePath = ExtractExePath(appKey);
                        found[processName] = new InstalledAppInfo(displayName, processName, exePath);
                    }
                }
            }
        }
    }

    private static void CollectFromRunningProcesses(string query, Dictionary<string, InstalledAppInfo> found)
    {
        try
        {
            foreach (var process in System.Diagnostics.Process.GetProcesses())
            {
                try
                {
                    if (!process.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var processName = $"{process.ProcessName}.exe";
                    if (found.ContainsKey(processName)) continue;

                    string? exePath = null;
                    try { exePath = process.MainModule?.FileName; } catch { /* acceso denegado es esperado */ }

                    var displayName = string.IsNullOrWhiteSpace(process.MainWindowTitle)
                        ? process.ProcessName
                        : $"{process.ProcessName} — {process.MainWindowTitle}";

                    found[processName] = new InstalledAppInfo(displayName, processName, exePath);
                }
                catch
                {
                    // Continúa con el siguiente proceso si hay error de acceso
                }
            }
        }
        catch
        {
            // Si falla la enumeracion de procesos, simplemente no agrega nada de esa fuente
        }
    }

    private static string? ExtractProcessName(RegistryKey appKey)
    {
        // Estrategia 1: DisplayIcon contiene el path del exe
        var displayIcon = appKey.GetValue("DisplayIcon") as string;
        if (!string.IsNullOrWhiteSpace(displayIcon))
        {
            var clean = displayIcon.Split(',')[0].Trim().Trim('"');
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetFileName(clean);
            }
        }

        // Estrategia 2: InstallLocation + buscar el primer exe
        var installLocation = appKey.GetValue("InstallLocation") as string;
        if (!string.IsNullOrWhiteSpace(installLocation) && Directory.Exists(installLocation))
        {
            var exe = Directory.GetFiles(installLocation, "*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (exe is not null) return Path.GetFileName(exe);
        }

        return null;
    }

    private static string? ExtractExePath(RegistryKey appKey)
    {
        var displayIcon = appKey.GetValue("DisplayIcon") as string;
        if (!string.IsNullOrWhiteSpace(displayIcon))
        {
            var clean = displayIcon.Split(',')[0].Trim().Trim('"');
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(clean))
            {
                return clean;
            }
        }

        return null;
    }
}

/// <summary>
/// Información de una aplicación instalada encontrada por el buscador.
/// </summary>
public sealed record InstalledAppInfo(
    string DisplayName,
    string ProcessName,
    string? ExecutablePath);
