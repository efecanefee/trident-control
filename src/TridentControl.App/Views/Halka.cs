using System.Windows;
using System.Windows.Media;

namespace TridentControl.App.Views;

/// <summary>Sıcaklık halkası: değer arttıkça yay tamamlanır. Değer yoksa yalnızca iz görünür.</summary>
public sealed class Halka : FrameworkElement
{
    private static DependencyProperty Kayit<T>(string ad, T varsayilan) => DependencyProperty.Register(ad, typeof(T), typeof(Halka),
        new FrameworkPropertyMetadata(varsayilan, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DegerProperty = Kayit<double?>(nameof(Deger), null);
    public static readonly DependencyProperty EnCokProperty = Kayit(nameof(EnCok), 100d);
    public static readonly DependencyProperty KalinlikProperty = Kayit(nameof(Kalinlik), 6d);
    public static readonly DependencyProperty RenkProperty = Kayit<Brush?>(nameof(Renk), null);
    public static readonly DependencyProperty IzProperty = Kayit<Brush?>(nameof(Iz), null);

    public double? Deger { get => (double?)GetValue(DegerProperty); set => SetValue(DegerProperty, value); }
    public double EnCok { get => (double)GetValue(EnCokProperty); set => SetValue(EnCokProperty, value); }
    public double Kalinlik { get => (double)GetValue(KalinlikProperty); set => SetValue(KalinlikProperty, value); }
    public Brush? Renk { get => (Brush?)GetValue(RenkProperty); set => SetValue(RenkProperty, value); }
    public Brush? Iz { get => (Brush?)GetValue(IzProperty); set => SetValue(IzProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var r = Math.Min(ActualWidth, ActualHeight) / 2 - Kalinlik / 2;
        if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(Iz, Kalinlik), c, r, r);
        if (Deger is not { } d || d <= 0) return;
        var oran = Math.Clamp(d / EnCok, 0, 0.9999);
        var aci = -Math.PI / 2 + oran * 2 * Math.PI;
        var bas = new Point(c.X, c.Y - r);
        var son = new Point(c.X + r * Math.Cos(aci), c.Y + r * Math.Sin(aci));
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(bas, false, false);
            s.ArcTo(son, new Size(r, r), 0, oran > 0.5, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, new Pen(Renk, Kalinlik) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
    }
}
