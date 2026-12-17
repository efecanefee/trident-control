using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TridentControl.App.Views;

public partial class IsiSeridi : UserControl
{
    private const double Min = 30, Max = 95;

    public static readonly DependencyProperty DegerProperty = DependencyProperty.Register(
        nameof(Deger), typeof(double?), typeof(IsiSeridi), new PropertyMetadata(null, (d, _) => ((IsiSeridi)d).Ciz()));

    public static readonly DependencyProperty SinirProperty = DependencyProperty.Register(
        nameof(Sinir), typeof(double), typeof(IsiSeridi), new PropertyMetadata(90.0, (d, _) => ((IsiSeridi)d).Ciz()));

    public static readonly DependencyProperty EtiketProperty = DependencyProperty.Register(
        nameof(Etiket), typeof(string), typeof(IsiSeridi), new PropertyMetadata(""));

    public IsiSeridi() => InitializeComponent();

    public double? Deger { get => (double?)GetValue(DegerProperty); set => SetValue(DegerProperty, value); }
    public double Sinir { get => (double)GetValue(SinirProperty); set => SetValue(SinirProperty, value); }
    public string Etiket { get => (string)GetValue(EtiketProperty); set => SetValue(EtiketProperty, value); }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Ciz();

    private void Ciz()
    {
        var ray = Math.Max(0, ActualWidth - 136);
        double Oran(double t) => Math.Clamp((t - Min) / (Max - Min), 0, 1);

        Rakam.Text = Deger is { } d ? $"{d:0}°" : "--";
        Rakam.Foreground = Deger >= Sinir ? (Brush)FindResource("Kor") : (Brush)FindResource("Murekkep");
        var dolu = Deger is { } v ? ray * Oran(v) : 0;
        Dolu.Clip = new RectangleGeometry(new Rect(0, 0, dolu, Dolu.Height), 5, 5);

        var x = ray * Oran(Sinir);
        Canvas.SetLeft(SinirCizgisi, x - 1);
        SinirYazisi.Text = $"{Sinir:0}° sınır";
        Canvas.SetLeft(SinirYazisi, Math.Max(0, x - 28));
    }
}
