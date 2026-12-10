using System.Text.Json;

namespace RemoteSupport.Admin;

public sealed class UpdateSettings
{
    public bool AutomaticChecksEnabled { get; set; } = true;
    public int CheckIntervalDays { get; set; } = 1;
    public DateTime? NextCheckUtc { get; set; }
    public DateTime? RemindAfterUtc { get; set; }
    public string? LastBackupPath { get; set; }
}

public static class UpdateSettingsStore
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RemoteSupport", "Admin");
    private static readonly string FilePath = Path.Combine(DirectoryPath, "update-settings.json");

    public static UpdateSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<UpdateSettings>(File.ReadAllText(FilePath)) ?? new UpdateSettings();
        }
        catch { /* Corrupt preferences fall back to safe defaults. */ }
        return new UpdateSettings();
    }

    public static void Save(UpdateSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, FilePath, true);
    }
}
