using System.Globalization;
using System.IO;
using System.Windows.Data;

namespace ChudoObuv.Views;

public sealed class ProductImageConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Resources", "Images");
        var name = Path.GetFileName(value as string);
        var path = Path.Combine(folder, name ?? "");
        // Запасное фото
        return File.Exists(path) ? path : Path.Combine(folder, "picture.png");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
