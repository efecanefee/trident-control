using TridentControl.Core.Tweaks;

namespace TridentControl.App.ViewModels;

/// <summary>Katalogdaki tek bir ayar satırı. Anahtar açılınca uygulanır, kapanınca yedekten geri döner.</summary>
public sealed class TweakItem(TweakDefinition def, TweakEngine engine, Action<string> report) : ObservableObject
{
    private TweakState _state = SafeState(engine, def);

    public TweakDefinition Definition => def;
    public string Title => def.Title;
    public string Description => def.Description;
    public string Note => string.Join("  ", new[]
    {
        def.Risk == "medium" ? "Orta risk." : null,
        def.RequiresRestart ? "Yeniden başlatma gerekir." : null,
    }.Where(x => x is not null));

    public bool IsOn
    {
        get => _state == TweakState.On;
        set
        {
            try
            {
                if (value) engine.Apply(def); else engine.Undo(def);
                report(value ? $"Uygulandı: {def.Title}" : $"Geri alındı: {def.Title}");
            }
            catch (Exception ex)
            {
                report($"{def.Title} değiştirilemedi: {ex.Message}");
            }
            Refresh();
        }
    }

    public bool IsPartial => _state == TweakState.Partial;

    public void Refresh()
    {
        _state = SafeState(engine, def);
        Raise(nameof(IsOn));
        Raise(nameof(IsPartial));
    }

    private static TweakState SafeState(TweakEngine e, TweakDefinition d)
    {
        try { return e.GetState(d); } catch { return TweakState.Off; }
    }
}
