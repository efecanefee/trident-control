using System.ComponentModel;
using System.Windows;
using TridentControl.App.ViewModels;

namespace TridentControl.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
    }

    // Kapanırken sessiz modu kapatıp fanları otomatiğe döndürmeden pencereyi bırakmıyoruz.
    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_closing) return;
        e.Cancel = true;
        _closing = true;
        await _vm.DisposeAsync();
        Close();
    }
}
