using TridentControl.Core.Tweaks;

namespace TridentControl.App.ViewModels;

/// <summary>Katalogdaki tek bir ayar satırı. Değişikliği MainViewModel arka planda sırayla yapar.</summary>
public sealed class TweakItem(TweakDefinition def, TweakEngine engine, Action<TweakItem, bool> change) : ObservableObject
{
    private TweakState _state = SafeState(engine, def);

    public TweakDefinition Definition => def;
    public string Title => def.Title;
    public string Description => def.Description;
    public bool IsSupported { get; } = SafeSupported(engine, def);

    public string Note => !IsSupported ? "Bu bilgisayarda geçerli değil." : string.Join(" ", new[]
    {
        _state == TweakState.Partial ? (Inverted ? "Bir kısmı zaten kapalı." : "Bir kısmı zaten açık.") : null,
        def.Risk == "medium" ? "Orta risk." : null,
        def.RequiresRestart ? "Yeniden başlatma gerekir." : null,
    }.Where(x => x is not null));

    public bool IsOn
    {
        get => _state == TweakState.On;
        set { if (value != IsOn) change(this, value); }
    }

    /// <summary>Servis gibi "kapatan" ayarlarda anahtar özelliğin kendisini gösterir: açık = çalışıyor, kapatınca ayar uygulanır.</summary>
    public bool Inverted => def.Inverted || def.Profile == "services";

    /// <summary>Ekrandaki anahtar. Inverted ise IsOn'un tersi.</summary>
    public bool Switch
    {
        get => Inverted ? !IsOn : IsOn;
        set { if (value != Switch) change(this, Inverted ? !value : value); }
    }

    /// <summary>Durum çubuğu için: "Kapatıldı: Saydamlık" gibi, ekrandaki anahtarın yönüyle.</summary>
    public string Done(bool applied) => $"{(applied != Inverted ? "Açıldı" : "Kapatıldı")}: {Title}";
    public string Doing(bool applied) => $"{(applied != Inverted ? "Açılıyor" : "Kapatılıyor")}: {Title}";

    public void Refresh()
    {
        _state = SafeState(engine, def);
        Raise(nameof(IsOn));
        Raise(nameof(Switch));
        Raise(nameof(Note));
    }

    private static TweakState SafeState(TweakEngine e, TweakDefinition d)
    {
        try { return e.GetState(d); } catch { return TweakState.Off; }
    }

    private static bool SafeSupported(TweakEngine e, TweakDefinition d)
    {
        try { return e.IsSupported(d); } catch { return false; }
    }
}
