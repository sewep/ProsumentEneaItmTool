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
            ProfilePlot.MouseMove += OnProfileMouseMove;
            ProfilePlot.MouseLeave += (_, _) => ShowHourDetails(-1);
            YearsPlot.MouseMove += OnYearsMouseMove;
            YearsPlot.MouseLeave += (_, _) => ShowYearsMonthDetails(-1);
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

            var chart = _viewModel?.Chart ?? AnalysisChart.Months;
            MonthsPlot.Visibility = chart == AnalysisChart.Months ? Visibility.Visible : Visibility.Collapsed;
            MapPlot.Visibility = chart == AnalysisChart.HourMap ? Visibility.Visible : Visibility.Collapsed;
            ProfilePlot.Visibility = chart == AnalysisChart.Profile ? Visibility.Visible : Visibility.Collapsed;
            YearsPlot.Visibility = chart == AnalysisChart.YearOverYear ? Visibility.Visible : Visibility.Collapsed;

            // Only the visible chart is drawn, the others are drawn when they are chosen.
            switch (chart)
            {
                case AnalysisChart.HourMap:
                    DrawMap();
                    break;
                case AnalysisChart.Profile:
                    DrawProfile();
                    break;
                case AnalysisChart.YearOverYear:
                    DrawYears();
                    break;
                default:
                    DrawMonths();
                    break;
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

            var mapValue = _viewModel?.EnergyValue ?? EnergyValue.Balance;
            var values = mapValue switch
            {
                EnergyValue.Taken => _map.Taken,
                EnergyValue.Fed => _map.Fed,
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
                EnergyValue.Taken => (new ScottPlot.Colormaps.CustomInterpolated([_mapLow, PlotTheme.Consumed]), new ScottPlot.Range(0, top)),
                EnergyValue.Fed => ((IColormap)new ScottPlot.Colormaps.CustomInterpolated([_mapLow, PlotTheme.Fed]), new ScottPlot.Range(0, top)),
                _ => (new ScottPlot.Colormaps.CustomInterpolated([PlotTheme.Consumed, _mapNeutral, PlotTheme.Difference]), new ScottPlot.Range(-top, top))
            };

            var colorBar = plot.Add.ColorBar(heatmap);
            _colorBar = colorBar;
            colorBar.Label = mapValue switch
            {
                EnergyValue.Taken => "pobrana" + BalancingSuffix + " [kWh]",
                EnergyValue.Fed => "wysłana" + BalancingSuffix + " [kWh]",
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

        #region Daily profile

        private IReadOnlyList<ProfileHour> _profile = [];
        private HorizontalSpan? _hourHighlight;
        private int _highlightedHour = -1;

        private void DrawProfile()
        {
            var plot = ProfilePlot.Plot;
            plot.Clear();
            _hourHighlight = null;
            _highlightedHour = -1;

            _profile = _viewModel?.Profile ?? [];
            if (_profile.All(x => x.Days == 0))
            {
                _profile = [];
                PlotTheme.Apply(plot);
                ProfilePlot.Refresh();
                return;
            }

            // Added first, so it stays behind the lines.
            _hourHighlight = plot.Add.HorizontalSpan(0, 1, PlotTheme.Grid.WithAlpha(0.8));
            _hourHighlight.LineStyle.Width = 0;
            _hourHighlight.IsVisible = false;

            // A point in the middle of its hour.
            var hours = _profile.Select(x => x.Hour + 0.5).ToArray();
            AddProfileLine(plot, hours, _profile.Select(x => x.AverageTaken).ToArray(), "Pobrana" + BalancingSuffix, PlotTheme.Consumed);
            AddProfileLine(plot, hours, _profile.Select(x => x.AverageFed).ToArray(), "Wysłana" + BalancingSuffix, PlotTheme.Fed);

            var ticks = Enumerable.Range(0, HourDayMap.HoursInDay / 3 + 1).Select(x => x * 3).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                ticks.Select(x => (double)x).ToArray(),
                ticks.Select(x => $"{x}:00").ToArray());
            plot.Axes.Left.Label.Text = "kWh w godzinie, średnio";
            plot.ShowLegend(Alignment.UpperLeft);

            PlotTheme.Apply(plot);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsX(0, HourDayMap.HoursInDay);
            var limits = plot.Axes.GetLimits();
            plot.Axes.SetLimitsY(0, limits.Top);
            ProfilePlot.Refresh();
        }

        private static void AddProfileLine(Plot plot, double[] hours, double[] values, string legend, Color color)
        {
            var line = plot.Add.Scatter(hours, values);
            line.LegendText = legend;
            line.Color = color;
            line.LineWidth = 2;
            line.MarkerSize = 6;
        }

        private void OnProfileMouseMove(object sender, MouseEventArgs e)
        {
            if (_profile.Count == 0)
            {
                return;
            }

            var hour = (int)Math.Floor(PlotMouse.GetCoordinates(ProfilePlot, e).X);
            ShowHourDetails(hour >= 0 && hour < _profile.Count ? hour : -1);
        }

        private void ShowHourDetails(int hour)
        {
            if (_hourHighlight is null || hour == _highlightedHour)
            {
                return;
            }

            _highlightedHour = hour;
            _hourHighlight.IsVisible = hour >= 0;

            if (hour >= 0)
            {
                var profileHour = _profile[hour];
                _hourHighlight.X1 = hour;
                _hourHighlight.X2 = hour + 1;

                var when = $"{hour:00}:00–{hour + 1:00}:00";
                PointInfo.Content = profileHour.Days == 0
                    ? $"{when}  brak danych"
                    : $"{when}  średnio: pobrana {profileHour.AverageTaken:N2} kWh  wysłana {profileHour.AverageFed:N2} kWh  bilans {profileHour.AverageBalance:+0.00;-0.00;0.00} kWh  (z {profileHour.Days:N0} dni)";
            }
            else
            {
                PointInfo.Content = string.Empty;
            }

            ProfilePlot.Refresh();
        }

        #endregion

        #region Year over year

        private static readonly string[] _monthNames =
            ["styczeń", "luty", "marzec", "kwiecień", "maj", "czerwiec", "lipiec", "sierpień", "wrzesień", "październik", "listopad", "grudzień"];

        private static readonly string[] _monthShortNames =
            ["sty", "lut", "mar", "kwi", "maj", "cze", "lip", "sie", "wrz", "paź", "lis", "gru"];

        // The oldest year is drawn with this part of the colour, mixed with the background.
        private const double OldestYearStrength = 0.35;

        private IReadOnlyList<YearMonths> _years = [];
        private HorizontalSpan? _yearsHighlight;
        private ScottPlot.Panels.LegendPanel? _yearsLegend;
        private int _highlightedYearsMonth = -1;

        private EnergyValue SelectedValue => _viewModel?.EnergyValue ?? EnergyValue.Balance;

        private double Value(MonthEnergy month) => SelectedValue switch
        {
            EnergyValue.Taken => Taken(month),
            EnergyValue.Fed => Fed(month),
            _ => Fed(month) - Taken(month)
        };

        private void DrawYears()
        {
            var plot = YearsPlot.Plot;
            plot.Clear();
            // The legend is a panel, clearing the plottables leaves it.
            if (_yearsLegend is not null)
            {
                plot.Axes.Remove(_yearsLegend);
                _yearsLegend = null;
            }

            _yearsHighlight = null;
            _highlightedYearsMonth = -1;

            _years = _viewModel?.Years ?? [];
            if (_years.Count == 0)
            {
                PlotTheme.Apply(plot);
                YearsPlot.Refresh();
                return;
            }

            // Added first, so it stays behind the lines.
            _yearsHighlight = plot.Add.HorizontalSpan(-0.5, 0.5, PlotTheme.Grid.WithAlpha(0.8));
            _yearsHighlight.LineStyle.Width = 0;
            _yearsHighlight.IsVisible = false;

            var value = SelectedValue;
            if (value == EnergyValue.Balance)
            {
                plot.Add.HorizontalLine(0, color: PlotTheme.ZeroLine);
            }

            var hue = value switch
            {
                EnergyValue.Taken => PlotTheme.Consumed,
                EnergyValue.Fed => PlotTheme.Fed,
                _ => PlotTheme.Difference
            };

            for (var i = 0; i < _years.Count; i++)
            {
                var year = _years[i];
                // Years are in order, so one hue from dim (oldest) to full (newest).
                var strength = _years.Count == 1 ? 1 : OldestYearStrength + (1 - OldestYearStrength) * i / (_years.Count - 1);
                var color = Mix(PlotTheme.Background, hue, strength);

                var runs = YearOverYear.Runs(year);
                for (var r = 0; r < runs.Count; r++)
                {
                    var line = plot.Add.Scatter(
                        runs[r].Select(x => (double)x).ToArray(),
                        runs[r].Select(x => Value(year.Months[x]!)).ToArray());
                    line.Color = color;
                    // The newest year is the one compared with the others, it stands out a bit more.
                    line.LineWidth = i == _years.Count - 1 ? 3 : 2;
                    line.MarkerSize = 7;
                    // One legend entry per year.
                    line.LegendText = r == 0 ? year.Year.ToString() : string.Empty;
                }
            }

            var months = Enumerable.Range(0, YearOverYear.MonthsInYear).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                months.Select(x => (double)x).ToArray(),
                months.Select(x => _monthShortNames[x]).ToArray());
            plot.Axes.Left.Label.Text = value switch
            {
                EnergyValue.Taken => "pobrana" + BalancingSuffix + " [kWh]",
                EnergyValue.Fed => "wysłana" + BalancingSuffix + " [kWh]",
                _ => "bilans" + BalancingSuffix + " [kWh]"
            };
            // Outside the data: the lines cross every corner of the chart. Several years can end in the same point,
            // so the years are not written next to the lines.
            _yearsLegend = plot.ShowLegend(Edge.Right);

            PlotTheme.Apply(plot);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsX(-0.5, YearOverYear.MonthsInYear - 0.5);
            YearsPlot.Refresh();
        }

        private static Color Mix(Color from, Color to, double strength)
        {
            byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * strength);
            return new Color(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
        }

        private void OnYearsMouseMove(object sender, MouseEventArgs e)
        {
            if (_years.Count == 0)
            {
                return;
            }

            var month = (int)Math.Round(PlotMouse.GetCoordinates(YearsPlot, e).X);
            ShowYearsMonthDetails(month >= 0 && month < YearOverYear.MonthsInYear ? month : -1);
        }

        private void ShowYearsMonthDetails(int month)
        {
            if (_yearsHighlight is null || month == _highlightedYearsMonth)
            {
                return;
            }

            _highlightedYearsMonth = month;
            _yearsHighlight.IsVisible = month >= 0;

            if (month >= 0)
            {
                _yearsHighlight.X1 = month - 0.5;
                _yearsHighlight.X2 = month + 0.5;

                var values = _years.Select(x => x.Months[month] is { } energy
                    ? $"{x.Year}: {Value(energy):N0} kWh"
                    : $"{x.Year}: –");
                PointInfo.Content = $"{_monthNames[month]}  " + string.Join("  ", values);
            }
            else
            {
                PointInfo.Content = string.Empty;
            }

            YearsPlot.Refresh();
        }

        #endregion


    }
}
