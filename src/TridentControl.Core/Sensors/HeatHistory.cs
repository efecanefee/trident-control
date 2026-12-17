using System.Globalization;

namespace TridentControl.Core.Sensors;

public readonly record struct HeatPoint(DateTimeOffset At, double? CpuC, double? GpuC, int? Rpm);

/// <summary>Son 24 saatin dakikalık kaydı. Düz CSV'dir; uygulama kapalıyken ölçüm yapılmaz ve grafikte boşluk kalır.</summary>
public sealed class HeatHistory
{
    public static readonly TimeSpan Span = TimeSpan.FromHours(24);
    private readonly string _path;
    private readonly List<HeatPoint> _points;
    private readonly object _gate = new();

    public HeatHistory(string path, DateTimeOffset now)
    {
        _path = path;
        _points = Read(path).Where(p => now - p.At < Span && p.At <= now).ToList();
        try
        {
            // Açılışta eskileri at; dosya sınırsız büyümesin.
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, _points.Select(Format));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Add(HeatPoint p)
    {
        lock (_gate)
        {
            _points.Add(p);
            _points.RemoveAll(x => p.At - x.At >= Span);
        }
        try { File.AppendAllText(_path, Format(p) + Environment.NewLine); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* geçmiş bellekte sürer */ }
    }

    public IReadOnlyList<HeatPoint> Points { get { lock (_gate) return _points.ToList(); } }

    /// <summary>24 saati eşit dilimlere böler; her dilimde en yüksek değer, ölçüm yoksa null.</summary>
    public static IReadOnlyList<double?> Buckets(IEnumerable<HeatPoint> points, Func<HeatPoint, double?> value, DateTimeOffset now, int count)
    {
        var r = new double?[count];
        foreach (var p in points)
        {
            var age = now - p.At;
            if (age < TimeSpan.Zero || age >= Span || value(p) is not { } v) continue;
            var i = count - 1 - (int)(age / Span * count);
            r[i] = r[i] is { } old ? Math.Max(old, v) : v;
        }
        return r;
    }

    private static string Format(HeatPoint p) => string.Create(CultureInfo.InvariantCulture, $"{p.At.ToUnixTimeSeconds()},{p.CpuC:0.#},{p.GpuC:0.#},{p.Rpm}");

    private static IEnumerable<HeatPoint> Read(string path)
    {
        string[] lines;
        try { lines = File.Exists(path) ? File.ReadAllLines(path) : []; } catch { yield break; }
        foreach (var l in lines)
        {
            var c = l.Split(',');
            if (c.Length != 4 || !long.TryParse(c[0], out var t) || t is < 0 or > 253402300799) continue;
            double? D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
            yield return new(DateTimeOffset.FromUnixTimeSeconds(t), D(c[1]), D(c[2]), (int?)D(c[3]));
        }
    }
}
