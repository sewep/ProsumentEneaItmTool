using ScottPlot;

namespace ProsumentEneaItmTool.UI.Theme
{
    /// <summary>
    /// Colours of the "Sterownia" theme for ScottPlot charts. Keep in sync with Sterownia.xaml.
    /// </summary>
    internal static class PlotTheme
    {
        public static readonly Color Background = Color.FromHex("#151B21");
        public static readonly Color Panel = Color.FromHex("#10151A");
        public static readonly Color Grid = Color.FromHex("#212A33");
        public static readonly Color ZeroLine = Color.FromHex("#3C4955");
        public static readonly Color Axis = Color.FromHex("#6F7D8A");
        public static readonly Color Line = Color.FromHex("#2D3944");
        public static readonly Color Text = Color.FromHex("#CDD5DD");
        public static readonly Color TextDim = Color.FromHex("#8D9AA6");

        public static readonly Color Consumed = Color.FromHex("#E8705F");
        public static readonly Color Fed = Color.FromHex("#5CC08A");
        public static readonly Color Difference = Color.FromHex("#5E9EEA");
        public static readonly Color FreeToUse = Color.FromHex("#B892E8");
        public static readonly Color Rce = Color.FromHex("#E8A33D");
        public static readonly Color Rcem = Color.FromHex("#4FC1B8");

        private const string FontName = "Bahnschrift";

        /// <summary>
        /// Applies the theme. Call after <see cref="Plot.Clear"/> and after adding the plottables,
        /// because the font is set on the axes and the legend that exist at that moment.
        /// </summary>
        public static void Apply(Plot plot)
        {
            plot.FigureBackground.Color = Background;
            plot.DataBackground.Color = Background;

            plot.Axes.Color(Axis);
            plot.Axes.FrameColor(Line);
            plot.Grid.MajorLineColor = Grid;

            plot.Legend.BackgroundColor = Panel;
            plot.Legend.OutlineColor = Line;
            plot.Legend.FontColor = Text;

            plot.Font.Set(FontName);
            plot.Legend.FontName = FontName;
        }
    }
}
