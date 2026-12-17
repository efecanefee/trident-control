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
