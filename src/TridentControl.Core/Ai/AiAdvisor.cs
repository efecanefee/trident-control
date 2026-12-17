using Anthropic;
using Anthropic.Models.Beta.Messages;

namespace TridentControl.Core.Ai;

/// <summary>
/// İsteğe bağlı "AI tanı" özelliği. Kullanıcının kendi Anthropic hesabıyla çalışır
/// (ANTHROPIC_API_KEY ortam değişkeni ya da `ant auth login`). Anahtar uygulamaya gömülmez, diske yazılmaz.
/// Sistem özetini okur, darboğazı ve güvenli önerileri sade Türkçe ile anlatır.
/// </summary>
public sealed class AiAdvisor
{
    private const string Model = "claude-opus-5-5";

    private const string SystemPrompt = """
        Sen bir Windows performans danışmanısın. Kullanıcı bir oyun/geliştirme bilgisayarının özetini paylaşıyor.
        Görevin:
        - En olası darboğazı (CPU, GPU, RAM, termal kısılma, güç ayarı) kısa ve gerekçeli söylemek.
        - En fazla 5 öneri vermek; her biri geri alınabilir ve güvenli olmalı.
        - Windows Defender'ı, güncellemeleri ya da güvenlik özelliklerini kapatmayı ASLA önermemek.
        - Emin olmadığın yerde bunu açıkça söylemek.
        Yanıtı Türkçe, madde işaretli ve 200 kelimeyi geçmeyecek şekilde yaz.
        """;

    private readonly AnthropicClient _client = new();

    public async Task<string> AnalyzeAsync(string report, CancellationToken ct = default)
    {
        var response = await _client.Beta.Messages.Create(new MessageCreateParams
        {
            Model = Model,
            MaxTokens = 4000,
            System = SystemPrompt,
            OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
            // Güvenlik sınıflandırıcısı reddederse uygun modele otomatik geçiş.
            Betas = ["server-side-fallback-2026-07-01"],
            Fallbacks = new Default(),
            Messages = [new BetaUserMessageParam { Content = report }],
        }, cancellationToken: ct);

        if (response.StopReason == "refusal")
            return "Bu istek yanıtlanamadı. Rapordaki bilgileri azaltıp tekrar deneyebilirsin.";

        return string.Join("\n", response.Content
            .Select(b => b.TryPickText(out var t) ? t.Text : null)
            .Where(t => !string.IsNullOrWhiteSpace(t)));
    }
}
