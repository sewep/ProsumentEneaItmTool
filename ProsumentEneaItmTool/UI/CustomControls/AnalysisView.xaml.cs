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
    /// Charts of the selected date range. The charts are drawn by <see cref="AnalysisPlots"/>; this view shows
    /// the chosen one and the details of the point under the mouse.
    /// </summary>
    public partial class AnalysisView : UserControl
    {
        private AnalysisVM? _viewModel;
        private AnalysisPlotOptions _options = new(false, EnergyValue.Balance, PlotTheme.Dark);

        private IReadOnlyList<MonthEnergy> _months = [];
        private HorizontalSpan? _monthHighlight;
        private int _highlightedMonth = -1;

        private HourDayMap _map = HourDayMap.Empty;
        private Crosshair? _mapCrosshair;
        private (int Column, int Hour) _highlightedCell = (-1, -1);
        private ScottPlot.Panels.ColorBar? _colorBar;

        private IReadOnlyList<ProfileHour> _profile = [];
        private HorizontalSpan? _hourHighlight;
        private int _highlightedHour = -1;

        private IReadOnlyList<YearMonths> _years = [];
        private HorizontalSpan? _yearsHighlight;
        private ScottPlot.Panels.LegendPanel? _yearsLegend;
        private int _highlightedYearsMonth = -1;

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

        private void DrawChart()
        {
            PointInfo.Content = string.Empty;
            _options = new AnalysisPlotOptions(
                _viewModel?.ShowBeforeBalancing ?? false,
                _viewModel?.EnergyValue ?? EnergyValue.Balance,
                PlotTheme.Dark);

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

        private void DrawMonths()
        {
            _months = _viewModel?.Months ?? [];
            _monthHighlight = AnalysisPlots.DrawMonths(MonthsPlot.Plot, _months, _options);
            _highlightedMonth = -1;
            MonthsPlot.Refresh();
        }

        private void OnMonthsMouseMove(object sender, MouseEventArgs e)
        {
            if (_months.Count == 0)
            {
                return;
            }

            var index = (int)Math.Round(PlotMouse.GetCoordinates(MonthsPlot, e).X);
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

                var taken = _options.Taken(month);
                var fed = _options.Fed(month);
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

        private void DrawMap()
        {
            var plot = MapPlot.Plot;
            // The colour bar is a panel, drawing again does not remove it.
            if (_colorBar is not null)
            {
                plot.Axes.Remove(_colorBar);
            }

            _map = _viewModel?.Map ?? HourDayMap.Empty;
            (_colorBar, _mapCrosshair) = AnalysisPlots.DrawMap(plot, _map, _options);
            _highlightedCell = (-1, -1);
            MapPlot.Refresh();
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
                _mapCrosshair.Position = new Coordinates(column + 0.5, AnalysisPlots.HourCenter(hour));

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

        private void DrawProfile()
        {
            _profile = _viewModel?.Profile ?? [];
            _hourHighlight = AnalysisPlots.DrawProfile(ProfilePlot.Plot, _profile, _options);
            _highlightedHour = -1;
            if (_hourHighlight is null)
            {
                _profile = [];
            }

            ProfilePlot.Refresh();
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

        private void DrawYears()
        {
            var plot = YearsPlot.Plot;
            // The legend is a panel, drawing again does not remove it.
            if (_yearsLegend is not null)
            {
                plot.Axes.Remove(_yearsLegend);
            }

            _years = _viewModel?.Years ?? [];
            (_yearsHighlight, _yearsLegend) = AnalysisPlots.DrawYears(plot, _years, _options);
            _highlightedYearsMonth = -1;
            YearsPlot.Refresh();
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
                    ? $"{x.Year}: {_options.ValueOf(energy):N0} kWh"
                    : $"{x.Year}: –");
                PointInfo.Content = $"{AnalysisPlots.MonthNames[month]}  " + string.Join("  ", values);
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
