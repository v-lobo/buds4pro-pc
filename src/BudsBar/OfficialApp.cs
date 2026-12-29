using System.ComponentModel;
using System.Diagnostics;

namespace BudsBar;

/// <summary>Samsung's Galaxy Buds app. Only one app at a time can control the earbuds.</summary>
public static class OfficialApp
{
    private const string PackageName = "SAMSUNGELECTRONICSCO.LTD.GalaxyBuds";
    private const string AppId = PackageName + "_3c1yjt4zspk6g!App";
    private static readonly string[] ProcessNames = ["BudsManager", "QuickControls"];

    public static bool IsRunning
    {
        get
        {
            var processes = Find();
            processes.ForEach(p => p.Dispose());
            return processes.Count > 0;
        }
    }

    public static void Open() =>
        Process.Start(new ProcessStartInfo("explorer.exe", $@"shell:AppsFolder\{AppId}"));

    public static void Close()
    {
        foreach (var process in Find())
        {
            using (process)
            {
                try { process.Kill(); }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { /* Already gone. */ }
            }
        }
    }

    private static List<Process> Find() => ProcessNames.SelectMany(Process.GetProcessesByName).Where(IsOfficial).ToList();

    private static bool IsOfficial(Process process)
    {
        try { return process.MainModule?.FileName.Contains(PackageName, StringComparison.OrdinalIgnoreCase) == true; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }
    }
}
