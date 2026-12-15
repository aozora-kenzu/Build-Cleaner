using System.Text.Json;
using BuildCleaner.Core.Models;

namespace BuildCleaner.Core.Storage;

public sealed class PortableStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string AppDirectory { get; }
    public string DataDirectory { get; }
    public string WindowStatePath { get; }
    public string SettingsPath { get; }
    public string LogsDirectory { get; }
    public string LogFilePath { get; }

    public PortableStorage(string? baseDirectoryOverride = null)
    {
        string exeDir = !string.IsNullOrWhiteSpace(baseDirectoryOverride)
            ? Path.GetFullPath(baseDirectoryOverride)
            : Path.GetFullPath(AppContext.BaseDirectory);

        AppDirectory = exeDir;
        DataDirectory = Path.Combine(exeDir, "data");
        WindowStatePath = Path.Combine(DataDirectory, "window-state.json");
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
        LogsDirectory = Path.Combine(DataDirectory, "logs");
        LogFilePath = Path.Combine(LogsDirectory, "build-cleaner.log");

        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    public WindowState LoadWindowState()
    {
        try
        {
            if (!File.Exists(WindowStatePath))
            {
                return new WindowState();
            }
            string json = File.ReadAllText(WindowStatePath);
            WindowState? ws = JsonSerializer.Deserialize<WindowState>(json, JsonOptions);
            if (ws is null)
            {
                return new WindowState();
            }
            ws.Width = double.IsFinite(ws.Width) && ws.Width >= 900
                ? ws.Width
                : 1260;
            ws.Height = double.IsFinite(ws.Height) && ws.Height >= 600
                ? ws.Height
                : 780;
            return ws;
        }
        catch
        {
            return new WindowState();
        }
    }

    public void SaveWindowState(WindowState state)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            WindowState copy = new()
            {
                Width = double.IsFinite(state.Width) && state.Width >= 900
                    ? state.Width
                    : 1260,
                Height = double.IsFinite(state.Height) && state.Height >= 600
                    ? state.Height
                    : 780,
                X = state.X,
                Y = state.Y,
                Maximized = state.Maximized
            };
            string json = JsonSerializer.Serialize(copy, JsonOptions);
            string tmp = WindowStatePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, WindowStatePath, overwrite: true);
        }
        catch
        {
            // Ignore write failures in constrained environments
        }
    }

    public PortableSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new PortableSettings();
            }
            string json = File.ReadAllText(SettingsPath);
            PortableSettings? settings = JsonSerializer.Deserialize<PortableSettings>(json, JsonOptions);
            return settings ?? new PortableSettings();
        }
        catch
        {
            return new PortableSettings();
        }
    }

    public void SaveSettings(PortableSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            string tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, SettingsPath, overwrite: true);
        }
        catch
        {
            // Ignore write failures in constrained environments
        }
    }

    public void AppendLog(string level, string message)
    {
        try
        {
            Directory.CreateDirectory(LogsDirectory);
            string timestamp = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            string line = $"{timestamp} [{level}] {message}{Environment.NewLine}";
            File.AppendAllText(LogFilePath, line);
        }
        catch
        {
            // Ignore log write failures
        }
    }
}
