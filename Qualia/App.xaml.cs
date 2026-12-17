using Qualia.Controls.Splash;
using Qualia.Tools;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Qualia;

public partial class App : Application
{
    //[assembly: System.Reflection.AssemblyVersion("1.0.*")]

    public App()
    {
        SetWorkingDirectory();

        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_OnUnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_OnUnobservedTaskException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        SplashWindow.Open();

        base.OnStartup(e);
    }

    private const string WorkingFolderName = "Working";

    // The executable is built into Working\Bin\<Configuration>\<TargetFramework>\,
    // so the Working folder is found by walking up from the executable's folder.
    // This makes the program independent of the directory it was started from.
    // All the file paths in the program are relative to this folder, see FileHelper.
    private static void SetWorkingDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null)
        {
            if (string.Equals(directory.Name, WorkingFolderName, StringComparison.OrdinalIgnoreCase))
            {
                Directory.SetCurrentDirectory(directory.FullName);
                return;
            }

            directory = directory.Parent;
        }
    }

    private void TaskScheduler_OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
    {
        try
        {
            Logger.OnUnhandledException(e.Exception);
        }
        finally
        {
            TerminateApplication();
        }
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Logger.OnUnhandledException(e.Exception);
        }
        finally
        {
            TerminateApplication();
        }
    }

    private void CurrentDomain_OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        try
        {
            Logger.OnUnhandledException((Exception)e.ExceptionObject);
        }
        finally
        {
            TerminateApplication();
        }
    }

    private void TerminateApplication()
    {
        try
        {
            if (Current != null)
            {
                Current.Dispatcher.Invoke(() =>
                {
                    try
                    {
                        Current.Shutdown();
                    }
                    catch (Exception ex)
                    {
                        Logger.LogException(ex);
                    }
                });
            }
        }
        catch (Exception ex2)
        {
            Logger.LogException(ex2);
        }
    }
}