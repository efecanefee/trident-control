using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using TridentControl.App.ViewModels;
using Forms = System.Windows.Forms;

namespace TridentControl.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private Tepsi? _tray;
    private KisayolTusu? _hotkey;
    private bool _closing, _ready, _exit, _onAc = IsOnAc();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        // Kaydırma alanı sayfalar arasında ortak; yeni sayfa hep baştan açılsın.
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.Page)) Kaydirici.ScrollToTop(); };
        IsVisibleChanged += (_, _) => _vm.Visible = IsVisible;
        SizeChanged += (_, e) => _vm.SetWidth(e.NewSize.Width);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Tema.PaintTitleBar(this);
        var source = (HwndSource)PresentationSource.FromVisual(this)!;
        _vm.Bench.MouseSource = new FareOlcer(source).CollectAsync;
        _tray = new Tepsi(ShowFromTray, ToggleQuiet, () => _ = _vm.ToggleCoolAsync(), () => { _exit = true; Close(); });
        _vm.Notify += (title, text, click) => _tray?.Notify(title, text, click);
        _ = _vm.CheckHybridAsync();
        _hotkey = new KisayolTusu(source, ToggleQuiet);
        _vm.QuietChanged += () => _tray?.SetState(_vm.QuietOn);
        _vm.PreferencesChanged += ApplyHotkey;
        _vm.ExitRequested += () => { _exit = true; Close(); };
        ApplyHotkey();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    private void ApplyHotkey()
    {
        if (!_vm.Hotkey) _hotkey?.Dispose();
        else if (_hotkey?.Enable() == false) _vm.Say("Ctrl + Alt + Q başka bir programda kullanılıyor, kısayol açılamadı.");
    }

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private async void ToggleQuiet()
    {
        await _vm.ToggleQuietAsync();
        if (!IsVisible || !IsActive) _tray?.Notify(_vm.QuietOn ? "Sessiz mod açık" : "Sessiz mod kapalı", _vm.QuietReason);
    }

    private static bool IsOnAc() => Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Online;

    /// <summary>Prize takılınca sessiz modu önerir; prizden çekilince kapatır, çünkü pilde fanlar zaten sakindir.</summary>
    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(async () =>
    {
        var ac = IsOnAc();
        if (e.Mode != PowerModes.StatusChange || ac == _onAc) return;
        _onAc = ac;
        if (!ac) await _vm.CheckHybridAsync();
        if (!ac && _vm.QuietOn)
        {
            await _vm.ToggleQuietAsync();
            _vm.Say("Prizden çekildi, sessiz mod kapatıldı.");
        }
        else if (ac && !_vm.QuietOn && _vm.SuggestQuietOnAc)
            _tray?.Notify("Prize takıldı", "Fanlar hızlanabilir. Sessiz modu açmak için buraya tıkla.", () => _ = _vm.ToggleQuietAsync());
    });

    /// <summary>Windows kapanırken: pencereyi bekletmeden fanları otomatiğe döndür.</summary>
    public void PrepareForShutdown()
    {
        _ready = true;
        Task.Run(async () => await _vm.DisposeAsync()).Wait(TimeSpan.FromSeconds(4));
    }

    // Kapanırken sessiz modu kapatıp fanları otomatiğe döndürmeden pencereyi bırakmıyoruz.
    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_ready) return;
        e.Cancel = true;
        if (_closing) return;
        if (_vm.CloseToTray && !_exit) { Hide(); return; }
        _closing = true;
        try { await _vm.DisposeAsync(); }
        finally
        {
            _ready = true;
            // Closing olayı sürerken Close() çağrılamaz; olay bittikten sonra kapat.
            _ = Dispatcher.InvokeAsync(Close);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _hotkey?.Dispose();
        _tray?.Dispose();
        if (_vm.Uninstalling) MainViewModel.DeleteData();
        base.OnClosed(e);
    }
}
