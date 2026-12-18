using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace TridentControl.App.Views;

/// <param name="RenkAnahtari">Temadaki fırçanın adı (Seri1, Seri2); tema değişince grafik de değişir.</param>
public sealed record GrafikSeri(string Ad, IReadOnlyList<double?> Degerler, string RenkAnahtari);

/// <summary>
/// Zaman içinde bir ya da iki seri: ince yatay ızgara, sağda değer ekseni, üzerine gelince dikey çizgi ve o anın değerleri.
/// Ölçüm olmayan aralıklar boşluk olarak kalır, uydurma değerle doldurulmaz.
/// </summary>
public sealed class SeriGrafik : FrameworkElement
{
    private const double Eksen = 44, Ust = 8, Alt = 4;
    private double? _fareX;

    private static DependencyProperty Kayit<T>(string ad, T varsayilan) => DependencyProperty.Register(ad, typeof(T), typeof(SeriGrafik),
        new FrameworkPropertyMetadata(varsayilan, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SerilerProperty = Kayit<IReadOnlyList<GrafikSeri>?>(nameof(Seriler), null);
    public static readonly DependencyProperty EnCokProperty = Kayit(nameof(EnCok), 0d);
    public static readonly DependencyProperty BirimProperty = Kayit(nameof(Birim), "");
    public static readonly DependencyProperty SureProperty = Kayit(nameof(Sure), TimeSpan.FromMinutes(1));

    public IReadOnlyList<GrafikSeri>? Seriler { get => (IReadOnlyList<GrafikSeri>?)GetValue(SerilerProperty); set => SetValue(SerilerProperty, value); }
    /// <summary>0: en büyük değere göre yuvarlanır.</summary>
    public double EnCok { get => (double)GetValue(EnCokProperty); set => SetValue(EnCokProperty, value); }
    public string Birim { get => (string)GetValue(BirimProperty); set => SetValue(BirimProperty, value); }
    public TimeSpan Sure { get => (TimeSpan)GetValue(SureProperty); set => SetValue(SureProperty, value); }

    private Brush Firca(string anahtar) => TryFindResource(anahtar) as Brush ?? Brushes.Gray;

    private double Ust_Sinir(IReadOnlyList<GrafikSeri> s)
    {
        if (EnCok > 0) return EnCok;
        var m = s.SelectMany(x => x.Degerler).Max() ?? 1;
        var adim = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(m, 1))));
        return Math.Ceiling(m * 1.1 / adim) * adim;
    }

    private FormattedText Yazi(string t, Brush b, double boyut = 11) =>
        new(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            boyut, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth - Eksen, h = ActualHeight - Ust - Alt;
        if (w < 20 || h < 20) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // fare her yerde yakalansın
        var izgara = new Pen(Firca("Cizgi"), 1);
        var sis = Firca("Sis");
        if (Seriler is not { Count: > 0 } seriler || seriler.All(s => s.Degerler.All(v => v is null)))
        {
            var bos = Yazi("Henüz ölçüm yok", sis, 12);
            dc.DrawText(bos, new Point((w - bos.Width) / 2, Ust + (h - bos.Height) / 2));
            return;
        }

        var ust = Ust_Sinir(seriler);
        double Y(double v) => Ust + h * (1 - Math.Clamp(v / ust, 0, 1));
        foreach (var oran in new[] { 0, 0.5, 1 })
        {
            var y = Math.Round(Ust + h * (1 - oran)) + 0.5;
            dc.DrawLine(izgara, new Point(0, y), new Point(w, y));
            var etiket = Yazi($"{ust * oran:0}{Birim}", sis);
            dc.DrawText(etiket, new Point(w + 8, y - etiket.Height / 2));
        }

        foreach (var s in seriler)
        {
            var n = s.Degerler.Count;
            if (n < 2) continue;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                var acik = false;
                for (var i = 0; i < n; i++)
                {
                    if (s.Degerler[i] is not { } v) { acik = false; continue; }
                    var p = new Point(w * i / (n - 1), Y(v));
                    if (acik) c.LineTo(p, true, true); else c.BeginFigure(p, false, false);
                    acik = true;
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(Firca(s.RenkAnahtari), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }

        if (_fareX is not { } fx || fx > w) return;
        var adet = seriler[0].Degerler.Count;
        var idx = (int)Math.Round(fx / w * (adet - 1));
        var x = w * idx / Math.Max(1, adet - 1);
        dc.DrawLine(new Pen(sis, 1), new Point(x, Ust), new Point(x, Ust + h));
        var satirlar = new List<string>();
        foreach (var s in seriler)
        {
            if (idx >= s.Degerler.Count) continue;
            var v = s.Degerler[idx];
            satirlar.Add($"{s.Ad}  {(v is { } d ? $"{d:0.#}{Birim}" : "ölçüm yok")}");
            if (v is { } dv) dc.DrawEllipse(Firca(s.RenkAnahtari), new Pen(Firca("Panel"), 2), new Point(x, Y(dv)), 4, 4);
        }
        var once = Sure * (1 - (double)idx / Math.Max(1, adet - 1));
        satirlar.Add(once.TotalSeconds < 3 ? "şimdi" : once.TotalMinutes < 1 ? $"{once.TotalSeconds:0} sn önce" : $"{once.TotalMinutes:0} dk önce");
        var metin = Yazi(string.Join("\n", satirlar), Firca("Murekkep"), 12);
        var kx = x + 12 + metin.Width + 20 > w ? x - metin.Width - 32 : x + 12;
        dc.DrawRoundedRectangle(Firca("Yuzey"), new Pen(Firca("Cizgi"), 1), new Rect(kx, Ust, metin.Width + 20, metin.Height + 14), 6, 6);
        dc.DrawText(metin, new Point(kx + 10, Ust + 7));
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); _fareX = e.GetPosition(this).X; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _fareX = null; InvalidateVisual(); }
}
