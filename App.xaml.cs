using System.Configuration;
using System.Data;
using System.Windows;

namespace AudioQuickWidget;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    public App()
    {
        this.DispatcherUnhandledException += (s, e) =>
        {
            try
            {
                System.IO.File.WriteAllText("crash_log.txt", e.Exception.ToString());
            }
            catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try
            {
                System.IO.File.WriteAllText("crash_domain_log.txt", e.ExceptionObject?.ToString() ?? "Unknown domain exception");
            }
            catch { }
        };
    }
}

