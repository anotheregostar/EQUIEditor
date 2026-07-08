using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace EQUILayoutStudio.Services;

public sealed class AppSettings
{
    public string? LastOpenedFile { get; set; }
    public bool ExpandTreeOnLoad { get; set; } = false;
    public bool PreserveFormattingOnSave { get; set; } = true;
    public List<string> RecentFiles { get; set; } = new();
}

public static class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public static string SettingsFilePath => Path.Combine(AppPaths.SettingsFolder, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            AppPaths.EnsureFoldersExist();
            if (!File.Exists(SettingsFilePath))
            {
                var defaults = new AppSettings();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(SettingsFilePath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to load settings. Using defaults.", ex);
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            AppPaths.EnsureFoldersExist();
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch (Exception ex)
        {
            Logger.Error("Failed to save settings.", ex);
        }
    }
}
