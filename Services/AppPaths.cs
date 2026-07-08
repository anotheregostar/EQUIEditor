using System;
using System.IO;

namespace EQUILayoutStudio.Services;

public static class AppPaths
{
    public static string RootFolder => AppContext.BaseDirectory;
    public static string SettingsFolder => Path.Combine(RootFolder, "settings");
    public static string LogsFolder => Path.Combine(RootFolder, "logs");
    public static string BackupsFolder => Path.Combine(RootFolder, "backups");
    public static string ExportsFolder => Path.Combine(RootFolder, "exports");

    public static void EnsureFoldersExist()
    {
        Directory.CreateDirectory(SettingsFolder);
        Directory.CreateDirectory(LogsFolder);
        Directory.CreateDirectory(BackupsFolder);
        Directory.CreateDirectory(ExportsFolder);
    }
}
