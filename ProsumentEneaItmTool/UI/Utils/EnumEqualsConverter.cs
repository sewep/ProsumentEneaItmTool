using System.Globalization;
using System.Windows.Data;

namespace ProsumentEneaItmTool.UI.Utils
{
    /// <summary>
    /// Binds a group of radio buttons to an enum: the button is checked when the value equals the converter parameter,
    /// checking it sets the value to the parameter.
    /// </summary>
    public class EnumEqualsConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return value is not null && value.Equals(parameter);
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return value is true ? parameter : Binding.DoNothing;
        }
    }
}
