using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using EQUILayoutStudio.Services;

namespace EQUILayoutStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        DispatcherUnhandledException += App_DispatcherUnhandledException;

        base.OnStartup(e);

        try
        {
            AppPaths.EnsureFoldersExist();
            Logger.Info("EQUI Editor started.");

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            ReportStartupException(ex);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Logger.Info("EQUI Editor closed.");
        }
        catch
        {
            // Ignore logging failures during shutdown.
        }

        base.OnExit(e);
    }

    private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ReportStartupException(e.Exception);
        e.Handled = true;
        Shutdown(-1);
    }

    private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            ReportStartupException(ex);
        }
    }

    private static void ReportStartupException(Exception ex)
    {
        var message = BuildExceptionMessage(ex);

        try
        {
            File.WriteAllText(
                Path.Combine(AppContext.BaseDirectory, "EQUIEditor_startup_error.txt"),
                message,
                Encoding.UTF8);
        }
        catch
        {
            // If writing next to the EXE fails, still try to show the message box below.
        }

        try
        {
            MessageBox.Show(
                message,
                "EQUI Editor startup error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // MessageBox can fail if WPF initialization is broken; the text file is the fallback.
        }
    }

    private static string BuildExceptionMessage(Exception ex)
    {
        var builder = new StringBuilder();
        builder.AppendLine("EQUI Editor failed to start.");
        builder.AppendLine();
        builder.AppendLine(ex.ToString());

        var inner = ex.InnerException;
        while (inner != null)
        {
            builder.AppendLine();
            builder.AppendLine("Inner exception:");
            builder.AppendLine(inner.ToString());
            inner = inner.InnerException;
        }

        return builder.ToString();
    }
}
