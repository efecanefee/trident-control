using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace TridentControl.App.Views;

/// <summary>Tekrarlanan "başlık + açıklama + anahtar" satırı. Alt çizgi isteğe bağlı.</summary>
public sealed class AnahtarSatiri : UserControl
{
    public static readonly DependencyProperty BaslikProperty = DependencyProperty.Register(nameof(Baslik), typeof(string), typeof(AnahtarSatiri), new PropertyMetadata(""));
    public static readonly DependencyProperty AciklamaProperty = DependencyProperty.Register(nameof(Aciklama), typeof(string), typeof(AnahtarSatiri), new PropertyMetadata(""));
    public static readonly DependencyProperty AcikProperty = DependencyProperty.Register(nameof(Acik), typeof(bool), typeof(AnahtarSatiri),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty CizgiProperty = DependencyProperty.Register(nameof(Cizgi), typeof(bool), typeof(AnahtarSatiri), new PropertyMetadata(true));

    public string Baslik { get => (string)GetValue(BaslikProperty); set => SetValue(BaslikProperty, value); }
    public string Aciklama { get => (string)GetValue(AciklamaProperty); set => SetValue(AciklamaProperty, value); }
    public bool Acik { get => (bool)GetValue(AcikProperty); set => SetValue(AcikProperty, value); }
    public bool Cizgi { get => (bool)GetValue(CizgiProperty); set => SetValue(CizgiProperty, value); }

    public AnahtarSatiri()
    {
        var anahtar = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Style = (Style)FindResource("Anahtar") };
        anahtar.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(Acik)) { Source = this, Mode = BindingMode.TwoWay });
        anahtar.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(Baslik)) { Source = this });
        DockPanel.SetDock(anahtar, Dock.Right);

        var baslik = new TextBlock { FontWeight = FontWeights.SemiBold };
        baslik.SetBinding(TextBlock.TextProperty, new Binding(nameof(Baslik)) { Source = this });
        var aciklama = new TextBlock { Style = (Style)FindResource("Aciklama") };
        aciklama.SetBinding(TextBlock.TextProperty, new Binding(nameof(Aciklama)) { Source = this });
        var metin = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
        metin.Children.Add(baslik);
        metin.Children.Add(aciklama);

        var satir = new DockPanel { Margin = new Thickness(0, 12, 0, 12) };
        satir.Children.Add(anahtar);
        satir.Children.Add(metin);

        var cizgi = new Border { Height = 1 };
        cizgi.SetResourceReference(Border.BackgroundProperty, "Cizgi");
        cizgi.SetBinding(VisibilityProperty, new Binding(nameof(Cizgi)) { Source = this, Converter = new BooleanToVisibilityConverter() });

        var kok = new StackPanel();
        kok.Children.Add(satir);
        kok.Children.Add(cizgi);
        Content = kok;
    }
}
