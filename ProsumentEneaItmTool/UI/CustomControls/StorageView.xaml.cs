using System.Windows;
using System.Windows.Controls;
using ProsumentEneaItmTool.UI.Theme;
using ScottPlot;

namespace ProsumentEneaItmTool.UI.CustomControls
{
    /// <summary>
    /// Simulation of a home battery: settings, savings, sizes and monthly taking from the grid.
    /// </summary>
    public partial class StorageView : UserControl
    {
        private static readonly Color _withoutColor = PlotTheme.Consumed.WithAlpha(0.35);
        private static readonly Color _withColor = PlotTheme.Consumed;

        private StorageVM? _viewModel;

        public StorageView()
        {
            InitializeComponent();

            DataContextChanged += OnDataContextChanged;
            DrawChart();
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_viewModel is not null)
            {
                _viewModel.ResultUpdated -= OnResultUpdated;
            }

            _viewModel = DataContext as StorageVM;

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
            var plot = MonthsPlot.Plot;
            plot.Clear();
            plot.Legend.ManualItems.Clear();

            var months = _viewModel?.Comparison?.TakenByMonth ?? [];
            if (months.Count == 0)
            {
                PlotTheme.Apply(plot);
                MonthsPlot.Refresh();
                return;
            }

            // Two bars per month: without and with the battery.
            var bars = new List<Bar>();
            for (var i = 0; i < months.Count; i++)
            {
                bars.Add(new Bar { Position = i - 0.2, Value = months[i].Without, FillColor = _withoutColor, Size = 0.4 });
                bars.Add(new Bar { Position = i + 0.2, Value = months[i].With, FillColor = _withColor, Size = 0.4 });
            }

            plot.Add.Bars(bars);

            var step = Math.Max(1, (int)Math.Ceiling(months.Count / 15.0));
            var labelled = Enumerable.Range(0, months.Count).Where(i => i % step == 0).ToArray();
            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                labelled.Select(x => (double)x).ToArray(),
                labelled.Select(x => months[x].Month.ToString("MM.yy")).ToArray());

            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "bez magazynu", FillColor = _withoutColor });
            plot.Legend.ManualItems.Add(new LegendItem { LabelText = "z magazynem", FillColor = _withColor });
            plot.ShowLegend(Alignment.UpperRight);

            PlotTheme.Apply(plot);
            plot.Axes.Margins(bottom: 0);
            plot.Axes.AutoScale();
            MonthsPlot.Refresh();
        }
    }
}
