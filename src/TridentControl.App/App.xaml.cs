using System.Windows;
using TridentControl.App.Views;
using TridentControl.Core;

namespace TridentControl.App;

public partial class App : Application
{
    private Mutex? _single;
    private EventWaitHandle? _show;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Tepside gizliyken ikinci kez açılırsa yeni kopya değil, açık olan pencere gelsin.
        // Geliştirirken açık kopyaya dokunmadan ikinci bir pencereyle bakabilmek için.
        var preview = Environment.GetEnvironmentVariable("TRIDENTCONTROL_ONIZLEME") == "1";
        var first = preview;
        if (!preview)
        try
        {
            _single = new Mutex(true, @"Local\TridentControl", out first);
            _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TridentControl.Show");
            if (!first) _show.Set();
        }
        catch (UnauthorizedAccessException) { first = false; } // yönetici olarak açık bir kopya var
        if (!first || (_show is null && !preview)) { Shutdown(); return; }

        DispatcherUnhandledException += (_, args) =>
        {
            ErrorLog.Write("arayüz", args.Exception);
            MessageBox.Show($"{args.Exception.Message}\n\nAyrıntılar hata günlüğüne yazıldı: {ErrorLog.FilePath}", "Beklenmeyen hata", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => { if (args.ExceptionObject is Exception ex) ErrorLog.Write("çökme", ex); };
        TaskScheduler.UnobservedTaskException += (_, args) => { ErrorLog.Write("arka plan", args.Exception); args.SetObserved(); };

        Tema.Apply(AppSettings.Load().Theme);
        Tema.Follow();
        var window = new MainWindow();
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        SessionEnding += (_, _) => window.PrepareForShutdown();
        if (_show is not null) ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => Dispatcher.BeginInvoke(window.ShowFromTray), null, Timeout.Infinite, false);
        // Windows ile başlayınca yalnızca tepsi simgesi açılır.
        if (e.Args.Contains(TridentControl.Core.Sys.AutoStart.TrayArgument) && AppSettings.Load().StartHidden)
            new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        else window.Show();
    }
}
