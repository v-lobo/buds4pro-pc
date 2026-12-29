using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace BudsBar;

/// <summary>Look of the panel. The numbers are what the settings file holds.</summary>
public enum PanelTheme { Solid = 0, Glass = 1 }

/// <summary>What this app remembers by itself. Everything else lives in the earbuds.</summary>
public sealed class AppSettings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "BudsBar";

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BudsBar", "settings.json");

    /// <summary>The earbuds do not store the custom curve, so it is kept here.</summary>
    public int[] CustomBands { get; set; } = new int[Protocol.BudsCommand.BandCount];

    /// <summary>Bluetooth address of the earbuds used last.</summary>
    public ulong? DeviceAddress { get; set; }

    public bool ShowBatteryInTray { get; set; }

    /// <summary>Show only the battery and the noise modes in the panel.</summary>
    public bool IsCollapsed { get; set; }

    public PanelTheme Theme { get; set; }

    /// <summary>How see-through the solid panel is, in percent.</summary>
    public int Transparency { get; set; }

    /// <summary>How much of the desktop the glass lets through, in percent.</summary>
    public int GlassTransparency { get; set; } = 50;

    /// <summary>Close Samsung's app without asking when it holds the earbuds' control channel.</summary>
    public bool AlwaysTakeOver { get; set; }

    public static AppSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
            if (settings is { CustomBands.Length: Protocol.BudsCommand.BandCount })
                return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // First run or a damaged file: start with the defaults.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(e);
        }
    }

    public static bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
                key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(RunValue, throwOnMissingValue: false);
        }
    }
}
