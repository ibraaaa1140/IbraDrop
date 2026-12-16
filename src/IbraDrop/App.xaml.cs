using System.Threading;
using System.Windows;

namespace IbraDrop;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        bool createdNew;
        _singleInstanceMutex = new Mutex(true, "IbraDrop_SingleInstance_Mutex_2026", out createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Aplikasi IbraDrop sudah berjalan.",
                "IbraDrop",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
