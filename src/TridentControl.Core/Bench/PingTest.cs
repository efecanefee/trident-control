using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace TridentControl.Core.Bench;

public sealed record PingTarget(string Name, string Detail, string Address);

/// <param name="Samples">Her deneme için ms; yanıt gelmediyse null.</param>
public sealed record PingResult(PingTarget Target, IReadOnlyList<double?> Samples)
{
    public double? Average => Samples.Any(s => s is not null) ? Samples.Average() : null;
    public double LossPercent => Samples.Count == 0 ? 0 : 100d * Samples.Count(s => s is null) / Samples.Count;

    /// <summary>Art arda iki yanıt arasındaki ortalama fark.</summary>
    public double Jitter
    {
        get
        {
            var v = Samples.OfType<double>().ToList();
            return v.Count < 2 ? 0 : v.Zip(v.Skip(1), (a, b) => Math.Abs(a - b)).Average();
        }
    }

    public string Summary => Average is not { } avg ? "Yanıt yok" : $"{avg:0} ms, oynama {Jitter:0.0} ms, kayıp %{LossPercent:0}";
}

/// <summary>Modeme, internete ve CS2 sunucularına aynı anda ping atar; gecikmenin nerede başladığını gösterir.</summary>
public static class PingTest
{
    public static async Task<IReadOnlyList<PingTarget>> TargetsAsync()
    {
        var list = new List<PingTarget>();
        if (Gateway() is { } gw) list.Add(gw);
        list.Add(new("Cloudflare", "İnternet", "1.1.1.1"));
        list.Add(new("Google", "İnternet", "8.8.8.8"));
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var json = await http.GetStringAsync("https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid=730");
            list.AddRange(ParseRelays(json, [("ist", "İstanbul"), ("vie", "Viyana"), ("fra", "Frankfurt"), ("waw", "Varşova")]));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException) { /* liste alınamazsa diğer hedefler yeter */ }
        return list;
    }

    /// <summary>Sunucu adresleri elle yazılmaz, her testte Valve'ın açık listesinden alınır.</summary>
    internal static List<PingTarget> ParseRelays(string json, (string Code, string City)[] cities)
    {
        var list = new List<PingTarget>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("pops", out var pops)) return list;
        foreach (var (code, city) in cities)
            if (pops.TryGetProperty(code, out var pop) && pop.TryGetProperty("relays", out var relays) && relays.GetArrayLength() > 0
                && relays[0].TryGetProperty("ipv4", out var ip) && IPAddress.TryParse(ip.GetString(), out _))
                list.Add(new($"CS2 {city}", "Valve sunucusu", ip.GetString()!));
        return list;
    }

    private static PingTarget? Gateway()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var ip = nic.GetIPProperties().GatewayAddresses.Select(g => g.Address)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
            if (ip is not null)
                return new("Modem", nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi bağlantısı" : "Kablolu bağlantı", ip.ToString());
        }
        return null;
    }

    public static async Task<IReadOnlyList<PingResult>> RunAsync(IReadOnlyList<PingTarget> targets, int rounds = 20, Action<IReadOnlyList<PingResult>>? progress = null)
    {
        var samples = targets.Select(_ => new List<double?>()).ToList();
        IReadOnlyList<PingResult> Snapshot() => targets.Select((t, i) => new PingResult(t, samples[i].ToList())).ToList();
        for (var r = 0; r < rounds; r++)
        {
            var replies = await Task.WhenAll(targets.Select(t => OneAsync(t.Address)));
            for (var i = 0; i < replies.Length; i++) samples[i].Add(replies[i]);
            progress?.Invoke(Snapshot());
            await Task.Delay(200);
        }
        return Snapshot();
    }

    private static async Task<double?> OneAsync(string address)
    {
        try
        {
            using var p = new Ping();
            var r = await p.SendPingAsync(address, 1000);
            return r.Status == IPStatus.Success ? r.RoundtripTime : null;
        }
        catch (PingException) { return null; }
    }
}
