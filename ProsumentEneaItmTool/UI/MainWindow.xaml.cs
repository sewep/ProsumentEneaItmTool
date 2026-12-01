using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // DWM window attributes, Windows 11 (the dark mode one also works on Windows 10 20H1+).
        private const int DwmUseImmersiveDarkMode = 20;
        private const int DwmBorderColor = 34;
        private const int DwmCaptionColor = 35;
        private const int DwmTextColor = 36;

        public MainWindow()
        {
            InitializeComponent();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            UseDarkTitleBar();
        }

        /// <summary>
        /// Paints the system title bar in the colours of the theme. Older systems ignore the attributes and keep the default bar.
        /// </summary>
        private void UseDarkTitleBar()
        {
            var hwnd = new WindowInteropHelper(this).Handle;

            SetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, 1);
            SetWindowAttribute(hwnd, DwmCaptionColor, ColorRef("Color.Rail"));
            SetWindowAttribute(hwnd, DwmBorderColor, ColorRef("Color.Line"));
            SetWindowAttribute(hwnd, DwmTextColor, ColorRef("Color.Text"));
        }

        private int ColorRef(string resourceKey)
        {
            var color = (Color)FindResource(resourceKey);
            return color.R | (color.G << 8) | (color.B << 16);
        }

        private static void SetWindowAttribute(IntPtr hwnd, int attribute, int value)
        {
            _ = DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private static string[] DroppedCsvFiles(DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files)
            {
                return [];
            }

            return files
                .Where(x => string.Equals(Path.GetExtension(x), ".csv", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            var canImport = DataContext is MainWindowVM vm
                && DroppedCsvFiles(e).Length > 0
                && vm.ImportFilesCommand.CanExecute(null);

            e.Effects = canImport ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (DataContext is MainWindowVM vm)
            {
                var files = DroppedCsvFiles(e);
                if (files.Length > 0)
                {
                    vm.ImportFilesCommand.Execute(files);
                }
            }

            e.Handled = true;
        }
    }
}
