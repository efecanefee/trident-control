using System.Windows;
using TridentControl.App.ViewModels;

namespace TridentControl.App.Views;

public partial class ProgramSecimi : Window
{
    public ProgramSecimi(IReadOnlyList<AppRow> rows)
    {
        InitializeComponent();
        Liste.ItemsSource = rows;
        SourceInitialized += (_, _) => Tema.PaintTitleBar(this);
    }

    private void Kaydet(object sender, RoutedEventArgs e) => DialogResult = true;
}
