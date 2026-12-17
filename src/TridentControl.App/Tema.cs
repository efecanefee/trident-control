using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace TridentControl.App;

/// <summary>Açık ve koyu palet arasında çalışırken geçiş yapar. "system" Windows'un uygulama temasını izler.</summary>
public static class Tema
{
    private static string _choice = "system";

    public static bool IsDark { get; private set; }

    public static void Apply(string choice)
    {
        _choice = choice;
        IsDark = choice == "dark" || (choice != "light" && SystemIsDark());
        var dicts = Application.Current.Resources.MergedDictionaries;
        var fresh = new ResourceDictionary { Source = new Uri($"/TridentControl;component/Themes/{(IsDark ? "Koyu" : "Acik")}.xaml", UriKind.Relative) };
        dicts[0] = fresh; // palet App.xaml'da hep ilk sırada
        foreach (Window w in Application.Current.Windows) PaintTitleBar(w);
    }

    public static void Follow() =>
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General && _choice == "system")
                Application.Current?.Dispatcher.BeginInvoke(() => Apply("system"));
        };

    public static void PaintTitleBar(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == 0) return;
        var on = IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(h, 20, ref on, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    private static bool SystemIsDark()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is 0;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
