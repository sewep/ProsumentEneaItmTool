using System.Globalization;
using System.Windows.Data;

namespace ProsumentEneaItmTool.UI.Utils
{
    /// <summary>
    /// Binds a group of radio buttons to an enum or a number: the button is checked when the value equals the converter
    /// parameter, checking it sets the value to the parameter. The parameter can be the value itself or its text.
    /// </summary>
    public class EnumEqualsConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return value is not null && (value.Equals(parameter) || string.Equals(value.ToString(), parameter?.ToString(), StringComparison.Ordinal));
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not true || parameter is null)
            {
                return Binding.DoNothing;
            }

            if (parameter is string text && targetType != typeof(string))
            {
                return targetType.IsEnum
                    ? Enum.Parse(targetType, text)
                    : System.Convert.ChangeType(text, targetType, CultureInfo.InvariantCulture);
            }

            return parameter;
        }
    }
}
