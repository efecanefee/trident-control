using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace TridentControl.App.Views;

/// <summary>Tek serilik küçük grafik: çizgi (zaman içinde) ya da çubuk (tek tek ölçümler). Boş değer çubukta kayıp olarak işaretlenir.</summary>
public sealed class Grafik : FrameworkElement
{
    private static DependencyProperty Reg<T>(string name, T def) => DependencyProperty.Register(name, typeof(T), typeof(Grafik),
        new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DegerlerProperty = Reg<IReadOnlyList<double?>?>(nameof(Degerler), null);
    public static readonly DependencyProperty EnCokProperty = Reg(nameof(EnCok), 0d);
    public static readonly DependencyProperty KapasiteProperty = Reg(nameof(Kapasite), 30);
    public static readonly DependencyProperty CubukProperty = Reg(nameof(Cubuk), false);
    public static readonly DependencyProperty BirimProperty = Reg(nameof(Birim), "");
    public static readonly DependencyProperty RenkProperty = Reg<Brush?>(nameof(Renk), null);
    public static readonly DependencyProperty KayipRengiProperty = Reg<Brush?>(nameof(KayipRengi), null);
    public static readonly DependencyProperty TabanProperty = Reg<Brush?>(nameof(Taban), null);

    public IReadOnlyList<double?>? Degerler { get => (IReadOnlyList<double?>?)GetValue(DegerlerProperty); set => SetValue(DegerlerProperty, value); }
    /// <summary>0: ölçek verinin en büyüğüne göre.</summary>
    public double EnCok { get => (double)GetValue(EnCokProperty); set => SetValue(EnCokProperty, value); }
    public int Kapasite { get => (int)GetValue(KapasiteProperty); set => SetValue(KapasiteProperty, value); }
    public bool Cubuk { get => (bool)GetValue(CubukProperty); set => SetValue(CubukProperty, value); }
    public string Birim { get => (string)GetValue(BirimProperty); set => SetValue(BirimProperty, value); }
    public Brush? Renk { get => (Brush?)GetValue(RenkProperty); set => SetValue(RenkProperty, value); }
    public Brush? KayipRengi { get => (Brush?)GetValue(KayipRengiProperty); set => SetValue(KayipRengiProperty, value); }
    public Brush? Taban { get => (Brush?)GetValue(TabanProperty); set => SetValue(TabanProperty, value); }

    private double Step => Cubuk ? ActualWidth / Kapasite : ActualWidth / Math.Max(1, Kapasite - 1);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 2) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // fare her yerde yakalansın
        dc.DrawRectangle(Taban, null, new Rect(0, h - 1, w, 1));
        if (Degerler is not { Count: > 0 } all) return;
        var v = all.Count > Kapasite ? all.Skip(all.Count - Kapasite).ToList() : all;
        var max = EnCok > 0 ? EnCok : Math.Max(1, (v.Max() ?? 1) * 1.15);
        double Y(double d) => (h - 2) * (1 - Math.Clamp(d / max, 0, 1)) + 1;

        if (Cubuk)
        {
            for (var i = 0; i < v.Count; i++)
            {
                var lost = v[i] is null;
                var top = lost ? 0 : Math.Min(h - 3, Y(v[i]!.Value));
                dc.DrawRoundedRectangle(lost ? KayipRengi : Renk, null, new Rect(i * Step, top, Math.Max(1, Step - 2), h - 1 - top), 2, 2);
            }
            return;
        }

        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            var open = false;
            for (var i = 0; i < v.Count; i++)
            {
                if (v[i] is not { } d) { open = false; continue; }
                var p = new Point((Kapasite - v.Count + i) * Step, Y(d));
                if (open) c.LineTo(p, true, true); else c.BeginFigure(p, false, false);
                open = true;
            }
        }
        g.Freeze();
        dc.DrawGeometry(null, new Pen(Renk, 2) { LineJoin = PenLineJoin.Round, EndLineCap = PenLineCap.Round }, g);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Degerler is not { Count: > 0 } all) { ToolTip = null; return; }
        var shown = Math.Min(all.Count, Kapasite);
        var slot = Cubuk ? (int)(e.GetPosition(this).X / Step) : (int)Math.Round(e.GetPosition(this).X / Step) - (Kapasite - shown);
        ToolTip = slot < 0 || slot >= shown ? null : all[all.Count - shown + slot] is { } d ? $"{d:0.#} {Birim}".Trim() : "Yanıt yok";
    }
}
