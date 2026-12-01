using ScottPlot;

namespace ProsumentEneaItmTool.UI.Theme
{
    /// <summary>
    /// Surface colours of a chart: everything except the series colours, which are the same on every surface.
    /// </summary>
    internal record PlotPalette(
        Color Background,
        Color Panel,
        Color Grid,
        Color ZeroLine,
        Color Axis,
        Color Line,
        Color Text,
        Color TextDim,
        Color MapLow,
        Color MapNeutral);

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

        public const string FontName = "Bahnschrift";

        /// <summary>
        /// The dark surface of the application.
        /// </summary>
        public static readonly PlotPalette Dark = new(
            Background, Panel, Grid, ZeroLine, Axis, Line, Text, TextDim,
            MapLow: Color.FromHex("#222B33"),
            MapNeutral: Color.FromHex("#2A333C"));

        /// <summary>
        /// A white surface for printed reports.
        /// </summary>
        public static readonly PlotPalette Light = new(
            Background: Color.FromHex("#FFFFFF"),
            Panel: Color.FromHex("#F6F7F9"),
            Grid: Color.FromHex("#E5E8EC"),
            ZeroLine: Color.FromHex("#9AA3AD"),
            Axis: Color.FromHex("#5B6670"),
            Line: Color.FromHex("#C9CFD6"),
            Text: Color.FromHex("#1F2933"),
            TextDim: Color.FromHex("#5B6670"),
            MapLow: Color.FromHex("#EEF1F4"),
            MapNeutral: Color.FromHex("#E6E9ED"));

        /// <summary>
        /// Applies the dark theme. Call after <see cref="Plot.Clear"/> and after adding the plottables,
        /// because the font is set on the axes and the legend that exist at that moment.
        /// </summary>
        public static void Apply(Plot plot) => Apply(plot, Dark);

        public static void Apply(Plot plot, PlotPalette palette)
        {
            plot.FigureBackground.Color = palette.Background;
            plot.DataBackground.Color = palette.Background;

            plot.Axes.Color(palette.Axis);
            plot.Axes.FrameColor(palette.Line);
            plot.Grid.MajorLineColor = palette.Grid;

            plot.Legend.BackgroundColor = palette.Panel;
            plot.Legend.OutlineColor = palette.Line;
            plot.Legend.FontColor = palette.Text;

            plot.Font.Set(FontName);
            plot.Legend.FontName = FontName;
        }
    }
}
