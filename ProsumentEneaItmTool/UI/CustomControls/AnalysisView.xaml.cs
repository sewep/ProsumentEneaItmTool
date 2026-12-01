using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.UI.Theme;
using ProsumentEneaItmTool.UI.Utils;
using ScottPlot;
using ScottPlot.Plottables;

namespace ProsumentEneaItmTool.UI.CustomControls
{
    /// <summary>
    /// Charts of the selected date range: energy of each month and of each hour of each day.
    /// </summary>
    public partial class AnalysisView : UserControl
    {
        // Months without complete data are drawn lighter.
        private const double IncompleteAlpha = 0.35;

        // The colour scale ends at the value not exceeded by this part of the hours.
        private const double ScalePercentile = 0.99;

        private AnalysisVM? _viewModel;
        private IReadOnlyList<MonthEnergy> _months = [];
        private HorizontalSpan? _monthHighlight;
        private int _highlightedMonth = -1;

        private HourDayMap _map = HourDayMap.Empty;
        private Crosshair? _mapCrosshair;
        private (int Column, int Hour) _highlightedCell = (-1, -1);
        private ScottPlot.Panels.ColorBar? _colorBar;

        public AnalysisView()
        {
            InitializeComponent();

            DataContextChanged += OnDataContextChanged;
            MonthsPlot.MouseMove += OnMonthsMouseMove;
            MonthsPlot.MouseLeave += (_, _) => ShowMonthDetails(-1);
            MapPlot.MouseMove += OnMapMouseMove;
            MapPlot.MouseLeave += (_, _) => ShowCellDetails(-1, -1);
            DrawChart();
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_viewModel is not null)
            {
                _viewModel.ResultUpdated -= OnResultUpdated;
            }

            _viewModel = DataContext as AnalysisVM;

            if (_viewModel is not null)
            {
                _viewModel.ResultUpdated += OnResultUpdated;
            }

            DrawChart();
        }

        private void OnResultUpdated(object? sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(DrawChart);
                return;
            }

            DrawChart();
        }

        private bool BeforeBalancing => _viewModel?.ShowBeforeBalancing ?? false;

        private string BalancingSuffix => BeforeBalancing ? " przed bil." : " po bil.";

        private void DrawChart()
        {
            PointInfo.Content = string.Empty;

            var isMap = _viewModel?.IsHourMap ?? false;
            MonthsPlot.Visibility = isMap ? Visibility.Collapsed : Visibility.Visible;
            MapPlot.Visibility = isMap ? Visibility.Visible : Visibility.Collapsed;

            // Only the visible chart is drawn, the other one is drawn when it is chosen.
            if (isMap)
            {
                DrawMap();
            }
            else
            {
                DrawMonths();
            }
        }

        #region Months

        private double Taken(MonthEnergy month) => BeforeBalancing ? month.TakenBeforeBalancing : month.TakenAfterBalancing;

        private double Fed(MonthEnergy month) => BeforeBalancing ? month.FedBeforeBalancing : month.FedAfterBalancing;

        private void DrawMonths()
        {
            var plot = MonthsPlot.Plot;
            plot.Clear();
            plot.Legend.ManualItems.Clear();
            _monthHighlight = null;
            _highlightedMonth = -1;

            _months = _viewModel?.Months ?? [];
            if (_months.Count == 0)
            {
                PlotTheme.Apply(plot);
                MonthsPlot.Refresh();
                return;
            }

            // Added first, so it stays behind the bars.
            _monthHighlight = plot.Add.HorizontalSpan(-0.5, 0.5, PlotTheme.Grid.WithAlpha(0.8));
            _monthHighlight.LineStyle.Width = 0;
            _monthHighlight.IsVisible = false;

            // Two bars per month: taken and fed.
            var bars = new List<Bar>();
            for (var i = 0; i < _months.Count; i++)
            {
                var alpha = _months[i].IsComplete ? 1.0 : IncompleteAlpha;
                bars.Add(new Bar { Position = i - 0.2, Value = Taken(_months[i]), FillColor = PlotTheme.Consumed.WithAlpha(alpha), Size = 0.4 });
                bars.Add(new Bar { Position = i + 0.2, Value = Fed(_months[i]), FillColor = PlotTheme.Fed.WithAlpha(alpha), Size = 0.4 });
            }

            plot.Add.Bars(bars);

            var step = Math.Max(1, (int)Math.Ceiling(_months.Count / 18.0));
            var labelled = Enumerable.Range(0, _months.Count).Where(i => i % step == 0).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                labelled.Select(x => (double)x).ToArray(),
                labelled.Select(x => _months[x].Month.ToString("MM.yy")).ToArray());
            plot.Axes.Left.Label.Text = "kWh";

            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "Pobrana" + BalancingSuffix, FillColor = PlotTheme.Consumed });
            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "Wysłana" + BalancingSuffix, FillColor = PlotTheme.Fed });
            plot.ShowLegend(Alignment.UpperLeft);

            PlotTheme.Apply(plot);
            plot.Axes.Margins(bottom: 0);
            plot.Axes.AutoScale();
            MonthsPlot.Refresh();
        }

        private void OnMonthsMouseMove(object sender, MouseEventArgs e)
        {
            if (_months.Count == 0)
            {
                return;
            }

            var mouse = PlotMouse.GetCoordinates(MonthsPlot, e);
            var index = (int)Math.Round(mouse.X);
            ShowMonthDetails(index >= 0 && index < _months.Count ? index : -1);
        }

        private void ShowMonthDetails(int index)
        {
            if (_monthHighlight is null || index == _highlightedMonth)
            {
                return;
            }

            _highlightedMonth = index;
            _monthHighlight.IsVisible = index >= 0;

            if (index >= 0)
            {
                var month = _months[index];
                _monthHighlight.X1 = index - 0.5;
                _monthHighlight.X2 = index + 0.5;

                var taken = Taken(month);
                var fed = Fed(month);
                var coverage = month.IsComplete ? "pełne dane" : $"dane z {month.Coverage:P0} godzin";
                PointInfo.Content = $"{month.Month:MM.yyyy}  pobrana {taken:N1} kWh  wysłana {fed:N1} kWh  różnica {fed - taken:+0.0;-0.0;0.0} kWh  ({coverage})";
            }
            else
            {
                PointInfo.Content = string.Empty;
            }

            MonthsPlot.Refresh();
        }

        #endregion

        #region Hour map

        private static readonly Color _mapLow = Color.FromHex("#222B33");
        private static readonly Color _mapNeutral = Color.FromHex("#2A333C");

        private void DrawMap()
        {
            var plot = MapPlot.Plot;
            plot.Clear();
            // The colour bar is a panel, clearing the plottables leaves it.
            if (_colorBar is not null)
            {
                plot.Axes.Remove(_colorBar);
                _colorBar = null;
            }

            _mapCrosshair = null;
            _highlightedCell = (-1, -1);

            _map = _viewModel?.Map ?? HourDayMap.Empty;
            var days = _map.Days.Length;
            if (days == 0)
            {
                PlotTheme.Apply(plot);
                MapPlot.Refresh();
                return;
            }

            var mapValue = _viewModel?.MapValue ?? MapValue.Balance;
            var values = mapValue switch
            {
                MapValue.Taken => _map.Taken,
                MapValue.Fed => _map.Fed,
                _ => _map.Balance()
            };
            var top = ScaleTop(values);

            var heatmap = plot.Add.Heatmap(values);
            // Row 0 (midnight) at the top, so a day reads from top to bottom.
            heatmap.Rectangle = new CoordinateRect(0, days, 0, HourDayMap.HoursInDay);
            heatmap.Smooth = false;
            heatmap.NaNCellColor = PlotTheme.Background;
            (heatmap.Colormap, heatmap.ManualRange) = mapValue switch
            {
                MapValue.Taken => (new ScottPlot.Colormaps.CustomInterpolated([_mapLow, PlotTheme.Consumed]), new ScottPlot.Range(0, top)),
                MapValue.Fed => ((IColormap)new ScottPlot.Colormaps.CustomInterpolated([_mapLow, PlotTheme.Fed]), new ScottPlot.Range(0, top)),
                _ => (new ScottPlot.Colormaps.CustomInterpolated([PlotTheme.Consumed, _mapNeutral, PlotTheme.Difference]), new ScottPlot.Range(-top, top))
            };

            var colorBar = plot.Add.ColorBar(heatmap);
            _colorBar = colorBar;
            colorBar.Label = mapValue switch
            {
                MapValue.Taken => "pobrana" + BalancingSuffix + " [kWh]",
                MapValue.Fed => "wysłana" + BalancingSuffix + " [kWh]",
                _ => "bilans" + BalancingSuffix + " [kWh]"
            };
            StyleColorBar(colorBar);

            _mapCrosshair = plot.Add.Crosshair(0, 0);
            _mapCrosshair.IsVisible = false;
            _mapCrosshair.MarkerShape = MarkerShape.None;
            _mapCrosshair.LineColor = PlotTheme.Text.WithAlpha(0.8);
            _mapCrosshair.LinePattern = LinePattern.Dashed;

            var hours = Enumerable.Range(0, HourDayMap.HoursInDay / 3).Select(x => x * 3).ToArray();
            plot.Axes.Left.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                hours.Select(HourCenter).ToArray(),
                hours.Select(x => $"{x}:00").ToArray());
            plot.Axes.Bottom.TickGenerator = DayTicks(_map.Days);
            plot.HideGrid();

            PlotTheme.Apply(plot);
            plot.Axes.SetLimits(0, days, 0, HourDayMap.HoursInDay);
            MapPlot.Refresh();
        }

        /// <summary>
        /// Y coordinate of the middle of the row of the given hour.
        /// </summary>
        private static double HourCenter(int hour) => HourDayMap.HoursInDay - hour - 0.5;

        /// <summary>
        /// Upper end of the colour scale: the value not exceeded by most of the hours, so single peaks do not fade the rest.
        /// </summary>
        private static double ScaleTop(double[,] values)
        {
            var magnitudes = values.Cast<double>().Where(x => !double.IsNaN(x)).Select(Math.Abs).Order().ToArray();
            if (magnitudes.Length == 0)
            {
                return 1;
            }

            var top = magnitudes[(int)(ScalePercentile * (magnitudes.Length - 1))];
            return top > 0 ? top : Math.Max(magnitudes[^1], 0.1);
        }

        /// <summary>
        /// Short ranges are labelled by weeks, longer ones by the first days of months.
        /// </summary>
        private static ScottPlot.TickGenerators.NumericManual DayTicks(DateTime[] days)
        {
            int[] labelled;
            string format;
            if (days.Length <= 62)
            {
                labelled = Enumerable.Range(0, days.Length).Where(i => i % 7 == 0).ToArray();
                format = "dd.MM";
            }
            else
            {
                var monthStarts = Enumerable.Range(0, days.Length).Where(i => days[i].Day == 1).ToArray();
                var step = Math.Max(1, (int)Math.Ceiling(monthStarts.Length / 16.0));
                labelled = monthStarts.Where((_, i) => i % step == 0).ToArray();
                format = "MM.yy";
            }

            return new ScottPlot.TickGenerators.NumericManual(
                labelled.Select(x => x + 0.5).ToArray(),
                labelled.Select(x => days[x].ToString(format)).ToArray());
        }

        private static void StyleColorBar(ScottPlot.Panels.ColorBar colorBar)
        {
            colorBar.LabelStyle.ForeColor = PlotTheme.TextDim;
            colorBar.LabelStyle.FontName = PlotTheme.FontName;
            colorBar.Axis.TickLabelStyle.ForeColor = PlotTheme.Axis;
            colorBar.Axis.TickLabelStyle.FontName = PlotTheme.FontName;
            colorBar.Axis.MajorTickStyle.Color = PlotTheme.Axis;
            colorBar.Axis.MinorTickStyle.Color = PlotTheme.Axis;
            colorBar.Axis.FrameLineStyle.Color = PlotTheme.Line;
        }

        private void OnMapMouseMove(object sender, MouseEventArgs e)
        {
            if (_map.Days.Length == 0)
            {
                return;
            }

            var mouse = PlotMouse.GetCoordinates(MapPlot, e);
            var column = (int)Math.Floor(mouse.X);
            var hour = HourDayMap.HoursInDay - 1 - (int)Math.Floor(mouse.Y);
            var inside = column >= 0 && column < _map.Days.Length && hour >= 0 && hour < HourDayMap.HoursInDay;
            ShowCellDetails(inside ? column : -1, inside ? hour : -1);
        }

        private void ShowCellDetails(int column, int hour)
        {
            if (_mapCrosshair is null || (column, hour) == _highlightedCell)
            {
                return;
            }

            _highlightedCell = (column, hour);
            _mapCrosshair.IsVisible = column >= 0;

            if (column >= 0)
            {
                _mapCrosshair.Position = new Coordinates(column + 0.5, HourCenter(hour));

                var day = _map.Days[column];
                var taken = _map.Taken[hour, column];
                var fed = _map.Fed[hour, column];
                var when = $"{day:ddd dd.MM.yyyy}  {hour:00}:00–{hour + 1:00}:00";
                PointInfo.Content = double.IsNaN(taken)
                    ? $"{when}  brak danych"
                    : $"{when}  pobrana {taken:N2} kWh  wysłana {fed:N2} kWh  bilans {fed - taken:+0.00;-0.00;0.00} kWh";
            }
            else
            {
                PointInfo.Content = string.Empty;
            }

            MapPlot.Refresh();
        }

        #endregion
    }
}
