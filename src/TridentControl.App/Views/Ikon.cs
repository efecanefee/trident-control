using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TridentControl.App.Views;

/// <summary>
/// Lucide çizgi ikonu (24×24 tasarım ölçüsü). Rengi çevresindeki yazı renginden alır, böylece seçili ve devre dışı
/// durumlarında metinle birlikte değişir. Çizgi kalınlığı Lucide'deki gibi 2 birimdir ve boyutla ölçeklenir.
/// </summary>
public sealed class Ikon : FrameworkElement
{
    public static readonly DependencyProperty SekilProperty = DependencyProperty.Register(nameof(Sekil), typeof(Geometry), typeof(Ikon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BoyutProperty = DependencyProperty.Register(nameof(Boyut), typeof(double), typeof(Ikon),
        new FrameworkPropertyMetadata(18d, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Ikon),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public Geometry? Sekil { get => (Geometry?)GetValue(SekilProperty); set => SetValue(SekilProperty, value); }
    public double Boyut { get => (double)GetValue(BoyutProperty); set => SetValue(BoyutProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public Ikon()
    {
        SnapsToDevicePixels = false;
        Focusable = false;
    }

    protected override Size MeasureOverride(Size available) => new(Boyut, Boyut);

    protected override void OnRender(DrawingContext dc)
    {
        if (Sekil is null) return;
        var k = Boyut / 24;
        var pen = new Pen(Foreground, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.PushTransform(new ScaleTransform(k, k));
        dc.DrawGeometry(null, pen, Sekil);
        dc.Pop();
    }
}
