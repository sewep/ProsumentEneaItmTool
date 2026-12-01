using System.Windows;

namespace ProsumentEneaItmTool.UI.Utils
{
    /// <summary>
    /// Passes the data context to elements outside the visual tree, e.g. data grid columns.
    /// </summary>
    public class BindingProxy : Freezable
    {
        public static readonly DependencyProperty DataProperty =
            DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy));

        public object? Data
        {
            get => GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        protected override Freezable CreateInstanceCore() => new BindingProxy();
    }
}
