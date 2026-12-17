using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace TridentControl.App;

/// <summary>Bildirim alanı simgesi: pencere açmadan sessiz mod.</summary>
public sealed class Tepsi : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _quiet;
    private Action? _balloonAction;

    public Tepsi(Action show, Action toggleQuiet, Action cool, Action exit)
    {
        _quiet = new Forms.ToolStripMenuItem("Sessiz mod", null, (_, _) => toggleQuiet());
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_quiet);
        menu.Items.Add("Serinlet (3 dakika)", null, (_, _) => cool());
        menu.Items.Add("TridentControl'ü aç", null, (_, _) => show());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Çık", null, (_, _) => exit());
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/TridentControl;component/Assets/trident.ico")).Stream;
        _icon = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize),
            Text = "TridentControl",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => show();
        _icon.BalloonTipClicked += (_, _) => { var a = _balloonAction; _balloonAction = null; a?.Invoke(); };
    }

    public void SetState(bool quietOn)
    {
        _quiet.Checked = quietOn;
        _icon.Text = quietOn ? "TridentControl: sessiz mod açık" : "TridentControl";
    }

    public void Notify(string title, string text, Action? onClick = null)
    {
        _balloonAction = onClick;
        _icon.ShowBalloonTip(6000, title, text, Forms.ToolTipIcon.None);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}

/// <summary>Ctrl + Alt + Q: her yerden sessiz modu açıp kapatır.</summary>
public sealed class KisayolTusu(HwndSource source, Action pressed) : IDisposable
{
    private const int Id = 0x5443, WmHotkey = 0x0312;
    private const uint Alt = 1, Ctrl = 2, NoRepeat = 0x4000;
    private bool _on;

    /// <returns>false: tuşu başka bir program kullanıyor.</returns>
    public bool Enable()
    {
        if (_on) return true;
        _on = RegisterHotKey(source.Handle, Id, Alt | Ctrl | NoRepeat, 'Q');
        if (_on) source.AddHook(Hook);
        return _on;
    }

    public void Dispose()
    {
        if (!_on) return;
        source.RemoveHook(Hook);
        UnregisterHotKey(source.Handle, Id);
        _on = false;
    }

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == WmHotkey && w == Id) { handled = true; pressed(); }
        return 0;
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint hwnd, int id);
}

/// <summary>Farenin ham girdi (WM_INPUT) zamanlarını toplar.</summary>
public sealed class FareOlcer(HwndSource source)
{
    private const int WmInput = 0x00FF;
    private readonly List<double> _times = new(8192);
    private long _start;

    public async Task<IReadOnlyList<double>> CollectAsync(TimeSpan duration)
    {
        _times.Clear();
        _start = System.Diagnostics.Stopwatch.GetTimestamp();
        var dev = new[] { new RawInputDevice { UsagePage = 1, Usage = 2, Flags = 0, Target = source.Handle } };
        if (!RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RawInputDevice>())) throw new InvalidOperationException("Fare verisi okunamadı");
        source.AddHook(Hook);
        try { await Task.Delay(duration); }
        finally
        {
            source.RemoveHook(Hook);
            dev[0].Flags = 1; // RIDEV_REMOVE
            dev[0].Target = 0;
            RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RawInputDevice>());
        }
        return _times.ToList();
    }

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == WmInput) _times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(_start).TotalMilliseconds);
        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice { public ushort UsagePage, Usage; public uint Flags; public nint Target; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices([In] RawInputDevice[] devices, uint count, uint size);
}
