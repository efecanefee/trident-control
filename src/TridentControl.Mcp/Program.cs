using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using TridentControl.Core.Backup;
using TridentControl.Core.Dev;
using TridentControl.Core.Power;
using TridentControl.Core.Sensors;
using TridentControl.Core.Sys;
using TridentControl.Core.Tweaks;

namespace TridentControl.Mcp;

/// <summary>
/// Yerel MCP sunucusu (stdio, satır başına bir JSON-RPC iletisi). Yalnızca okur: ayar değiştiren hiçbir araç yoktur
/// ve ağ bağlantısı açmaz. Yapay zekâ istemcisi bu programı kendisi başlatır.
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Tool(string Name, string Description, Func<object?> Run);

    private static readonly Tool[] Tools =
    [
        new("sicaklik", "İşlemci ve ekran kartı sıcaklığı (°C). Okunamayan değer null olur.", () =>
        {
            var r = new TemperatureMonitor(new AcpiThermalZoneSource(), new NvidiaSmiSource()).Read();
            return new { islemci = r.CpuC, ekranKarti = r.GpuC };
        }),
        new("ekran_karti", "NVIDIA ekran kartının kullanımı, saat hızı, belleği ve gücü.", () => GpuSample.Read()),
        new("sistem_kontrolu", "Bilgisayarı yavaşlatabilecek konular ile bellek ve disk doluluğu.", () => new
        {
            kontroller = SystemHealth.Run().Select(c => new { c.Title, c.Value, c.Advice, durum = c.Level.ToString() }),
            doluluk = SystemHealth.Disks().Prepend(SystemHealth.Memory()).Select(u => new { u.Name, u.Text, yuzde = Math.Round(u.Percent) }),
        }),
        new("ayarlar", "TridentControl kataloğundaki ayarlar ve şu an açık olup olmadıkları.", () =>
        {
            // Yedek dosyası yalnızca motorun kurulması için gerekir; hiçbir şey yazılmaz.
            var store = new BackupStore(BackupStore.DefaultPath);
            var engine = new TweakEngine(store, new PowerPlanService(store));
            return TweakCatalog.LoadFolder(Path.Combine(AppContext.BaseDirectory, "catalog"))
                .Select(t => new { t.Id, t.Title, t.Profile, t.Risk, destekleniyor = engine.IsSupported(t), durum = engine.GetState(t).ToString() });
        }),
        new("acilis_programlari", "Windows ile birlikte başlayan programlar.", () => StartupApps.List().Select(a => new { a.Name, a.Enabled, a.AllUsers })),
        new("acik_portlar", "Dinlenen portlar ve onları açan programlar.", () => DevTools.ListeningPorts()),
    ];

    public static void Main()
    {
        // Standart çıktı protokole ayrılmıştır; BOM'suz UTF-8 olmalı.
        var utf8 = new UTF8Encoding(false);
        using var input = new StreamReader(Console.OpenStandardInput(), utf8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
        while (input.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (Handle(line) is { } reply) output.WriteLine(reply);
        }
    }

    /// <returns>Yanıt; bildirimlere (id'siz iletilere) yanıt verilmez.</returns>
    internal static string? Handle(string line)
    {
        JsonNode? msg;
        try { msg = JsonNode.Parse(line); }
        catch (JsonException) { return Error(null, -32700, "JSON okunamadı"); }
        if (msg is not JsonObject o) return Error(null, -32600, "Geçersiz istek");
        if (!o.TryGetPropertyValue("id", out var id) || id is null) return null;

        switch ((string?)o["method"])
        {
            case "initialize":
                return Ok(id, new
                {
                    protocolVersion = (string?)o["params"]?["protocolVersion"] ?? "2025-06-18",
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "trident-control", version = "0.1.0" },
                });
            case "ping":
                return Ok(id, new { });
            case "tools/list":
                return Ok(id, new
                {
                    tools = Tools.Select(t => new
                    {
                        name = t.Name,
                        description = t.Description,
                        inputSchema = new { type = "object", properties = new { } },
                        annotations = new { readOnlyHint = true },
                    }),
                });
            case "tools/call":
                var name = (string?)o["params"]?["name"];
                if (Tools.FirstOrDefault(t => t.Name == name) is not { } tool) return Error(id, -32602, $"Bilinmeyen araç: {name}");
                try { return Ok(id, Content(JsonSerializer.Serialize(tool.Run(), Json), false)); }
                catch (Exception ex) { return Ok(id, Content(ex.Message, true)); }
            default:
                return Error(id, -32601, "Bilinmeyen yöntem");
        }
    }

    private static object Content(string text, bool isError) => new { content = new[] { new { type = "text", text } }, isError };

    private static string Ok(JsonNode id, object result) => JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }, Json);

    private static string Error(JsonNode? id, int code, string message) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code, message } }, Json);
}
