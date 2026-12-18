namespace TridentControl.Core.Sensors;

/// <summary>
/// Kısa süreli canlı ölçümler (en çok 1 saat) için halka arabellek. Diske yazılmaz.
/// Her örnekte aynı sayıda kanal vardır; okunamayan kanal null kalır.
/// </summary>
public sealed class LiveBuffer(int channels, int capacity = 1800)
{
    private readonly (DateTimeOffset At, double?[] Values)[] _items = new (DateTimeOffset, double?[])[capacity];
    private readonly object _gate = new();
    private int _next, _count;

    public void Add(DateTimeOffset at, params double?[] values)
    {
        if (values.Length != channels) throw new ArgumentException($"{channels} kanal bekleniyor", nameof(values));
        lock (_gate)
        {
            _items[_next] = (at, values);
            _next = (_next + 1) % capacity;
            _count = Math.Min(_count + 1, capacity);
        }
    }

    /// <summary>
    /// Son <paramref name="span"/> süresini <paramref name="points"/> eşit dilime böler; her dilimde kanalın ortalaması,
    /// ölçüm yoksa null. Böylece 1 dakika da 1 saat de aynı sayıda noktayla çizilir.
    /// </summary>
    public IReadOnlyList<double?> Series(int channel, TimeSpan span, int points, DateTimeOffset now)
    {
        var sum = new double[points];
        var n = new int[points];
        lock (_gate)
        {
            for (var k = 0; k < _count; k++)
            {
                var (at, v) = _items[(_next - 1 - k + capacity) % capacity];
                var age = now - at;
                if (age >= span) break;
                if (age < TimeSpan.Zero || v[channel] is not { } x) continue;
                var i = points - 1 - (int)(age / span * points);
                sum[i] += x;
                n[i]++;
            }
        }
        return Enumerable.Range(0, points).Select(i => n[i] == 0 ? (double?)null : sum[i] / n[i]).ToList();
    }
}
