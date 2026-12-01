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
    /// Charts of the selected date range: energy taken and fed in each month.
    /// </summary>
    public partial class AnalysisView : UserControl
    {
        // Months without complete data are drawn lighter.
        private const double IncompleteAlpha = 0.35;

        private AnalysisVM? _viewModel;
        private IReadOnlyList<MonthEnergy> _months = [];
        private HorizontalSpan? _highlight;
        private int _highlightedIndex = -1;

        public AnalysisView()
        {
            InitializeComponent();

            DataContextChanged += OnDataContextChanged;
            MonthsPlot.MouseMove += OnPlotMouseMove;
            MonthsPlot.MouseLeave += (_, _) => ShowMonthDetails(-1);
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

        private double Taken(MonthEnergy month) => BeforeBalancing ? month.TakenBeforeBalancing : month.TakenAfterBalancing;

        private double Fed(MonthEnergy month) => BeforeBalancing ? month.FedBeforeBalancing : month.FedAfterBalancing;

        private void DrawChart()
        {
            var plot = MonthsPlot.Plot;
            plot.Clear();
            plot.Legend.ManualItems.Clear();
            _highlight = null;
            _highlightedIndex = -1;
            PointInfo.Content = string.Empty;

            _months = _viewModel?.Months ?? [];
            if (_months.Count == 0)
            {
                PlotTheme.Apply(plot);
                MonthsPlot.Refresh();
                return;
            }

            // Added first, so it stays behind the bars.
            _highlight = plot.Add.HorizontalSpan(-0.5, 0.5, PlotTheme.Grid.WithAlpha(0.8));
            _highlight.LineStyle.Width = 0;
            _highlight.IsVisible = false;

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

            var suffix = BeforeBalancing ? " przed bil." : " po bil.";
            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "Pobrana" + suffix, FillColor = PlotTheme.Consumed });
            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "Wysłana" + suffix, FillColor = PlotTheme.Fed });
            plot.ShowLegend(Alignment.UpperLeft);

            PlotTheme.Apply(plot);
            plot.Axes.Margins(bottom: 0);
            plot.Axes.AutoScale();
            MonthsPlot.Refresh();
        }

        private void OnPlotMouseMove(object sender, MouseEventArgs e)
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
            if (_highlight is null || index == _highlightedIndex)
            {
                return;
            }

            _highlightedIndex = index;
            _highlight.IsVisible = index >= 0;

            if (index >= 0)
            {
                var month = _months[index];
                _highlight.X1 = index - 0.5;
                _highlight.X2 = index + 0.5;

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
    }
}
