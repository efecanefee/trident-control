using System.Globalization;

namespace TridentControl.Core.Bench;

/// <summary>
/// Kare süresi (ms) listesinden oyuncuların baktığı sayıları hesaplar.
/// Ortalama FPS tek başına yanıltır: takılmayı "1% low" ve "0.1% low" gösterir.
/// </summary>
public sealed record FrameStats(int Frames, double AvgFps, double OnePercentLowFps, double PointOnePercentLowFps, double P99FrameTimeMs, double StutterCount)
{
    public static FrameStats From(IReadOnlyList<double> frameTimesMs, double stutterFactor = 2.0)
    {
        var valid = frameTimesMs.Where(t => t is > 0 and < 1000).ToArray();
        if (valid.Length == 0) throw new ArgumentException("Geçerli kare yok", nameof(frameTimesMs));

        var sorted = valid.OrderBy(t => t).ToArray();
        var avgMs = valid.Average();

        // "1% low" = en yavaş %1 karenin ortalama FPS'i (CapFrameX/PresentMon ile aynı tanım).
        double LowFps(double fraction)
        {
            var n = Math.Max(1, (int)Math.Ceiling(sorted.Length * fraction));
            return 1000.0 / sorted[^n..].Average();
        }

        // Takılma: bir kare, kendinden önceki ~20 karenin ortalamasının stutterFactor katından uzunsa.
        var stutters = 0;
        for (var i = 20; i < valid.Length; i++)
        {
            var local = valid.AsSpan(i - 20, 20).ToArray().Average();
            if (valid[i] > local * stutterFactor) stutters++;
        }

        return new FrameStats(
            valid.Length,
            1000.0 / avgMs,
            LowFps(0.01),
            LowFps(0.001),
            Percentile(sorted, 0.99),
            stutters);
    }

    internal static double Percentile(double[] sorted, double p)
    {
        var rank = p * (sorted.Length - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }

    /// <summary>PresentMon CSV'sini okur. Yeni sürümlerde "FrameTime", eskilerde "MsBetweenPresents" sütunu.</summary>
    public static IReadOnlyList<double> ReadPresentMonCsv(string path)
    {
        using var reader = new StreamReader(path);
        var header = reader.ReadLine()?.Split(',') ?? throw new InvalidDataException("Boş CSV");
        var col = Array.FindIndex(header, h => h is "FrameTime" or "MsBetweenPresents");
        if (col < 0) throw new InvalidDataException("FrameTime / MsBetweenPresents sütunu yok");
        var list = new List<double>();
        while (reader.ReadLine() is { } line)
        {
            var cells = line.Split(',');
            if (cells.Length > col && double.TryParse(cells[col], NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                list.Add(v);
        }
        return list;
    }

    /// <summary>Optimizasyon öncesi/sonrası farkı, yüzde olarak.</summary>
    public static string Compare(FrameStats before, FrameStats after) =>
        $"Ortalama FPS {Pct(before.AvgFps, after.AvgFps)}, 1% low {Pct(before.OnePercentLowFps, after.OnePercentLowFps)}, takılma {before.StutterCount} → {after.StutterCount}";

    private static string Pct(double a, double b) =>
        (b - a) / a * 100 is var d && d >= 0 ? $"+%{d.ToString("0.0", CultureInfo.GetCultureInfo("tr-TR"))}" : $"-%{(-d).ToString("0.0", CultureInfo.GetCultureInfo("tr-TR"))}";
}
