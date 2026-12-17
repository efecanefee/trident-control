using System.Windows.Controls.Primitives;

namespace TridentControl.App.Views;

/// <summary>
/// Durumu yalnızca modelden gelen düğme. Mod açılamazsa (ör. bilgisayar çok sıcaksa) düğme yanlışlıkla açık görünmez.
/// Ekran okuyucular tıklama yerine doğrudan Toggle çağırır; o yol da komutu çalıştırır.
/// </summary>
public sealed class ModDugmesi : ToggleButton
{
    private bool _clicking;

    protected override void OnClick()
    {
        _clicking = true;
        try { base.OnClick(); } finally { _clicking = false; }
    }

    protected override void OnToggle()
    {
        if (!_clicking && Command?.CanExecute(CommandParameter) == true) Command.Execute(CommandParameter);
    }
}
