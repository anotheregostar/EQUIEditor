using System;
using System.IO;

namespace EQUILayoutStudio.Services;

public static class Logger
{
    private static readonly object LockObject = new();

    public static string LogFilePath => Path.Combine(AppPaths.LogsFolder, "editor.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message} | {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            AppPaths.EnsureFoldersExist();
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
            lock (LockObject)
            {
                File.AppendAllText(LogFilePath, line);
            }
        }
        catch
        {
            // Logging must never crash the editor.
        }
    }
}
