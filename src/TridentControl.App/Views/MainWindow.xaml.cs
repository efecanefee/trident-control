using System.ComponentModel;
using System.Windows;
using TridentControl.App.ViewModels;

namespace TridentControl.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private bool _closing, _ready;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        // Kaydırma alanı sayfalar arasında ortak; yeni sayfa hep baştan açılsın.
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.Page)) Kaydirici.ScrollToTop(); };
    }

    // Kapanırken sessiz modu kapatıp fanları otomatiğe döndürmeden pencereyi bırakmıyoruz.
    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_ready) return;
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        try { await _vm.DisposeAsync(); }
        finally
        {
            _ready = true;
            // Closing olayı sürerken Close() çağrılamaz; olay bittikten sonra kapat.
            _ = Dispatcher.InvokeAsync(Close);
        }
    }
}
