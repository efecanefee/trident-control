using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TridentControl.App.ViewModels;

/// <summary>Seçili sayfa adı parametreyle aynıysa görünür.</summary>
public sealed class PageVisibility : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Equals(value, parameter) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class EmptyToCollapsed : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            string s when s.Length > 0 => Visibility.Visible,
            System.Collections.ICollection c when c.Count > 0 => Visibility.Visible,
            bool b when b => Visibility.Visible,
            _ => Visibility.Collapsed,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Kaynak adını (ör. "i.fan") temadaki nesneye çevirir; menü ikonları bununla bağlanır.</summary>
public sealed class ResourceLookup : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key ? Application.Current.TryFindResource(key) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Sayıyı birimiyle yazar; değer yoksa "—".</summary>
public sealed class NumberText : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double d ? string.Format(culture, (string?)parameter ?? "{0:0}", d) : "—";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>true ise görünmez (BossaGizle'nin tersi).</summary>
public sealed class TrueToCollapsed : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
