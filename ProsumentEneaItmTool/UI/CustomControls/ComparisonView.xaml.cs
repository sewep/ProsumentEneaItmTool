using System.Windows;
using System.Windows.Controls;
using ProsumentEneaItmTool.UI.Theme;
using ScottPlot;

namespace ProsumentEneaItmTool.UI.CustomControls
{
    /// <summary>
    /// Bills of the same data in the different settlement systems.
    /// </summary>
    public partial class ComparisonView : UserControl
    {
        private ComparisonVM? _viewModel;

        public ComparisonView()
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

            _viewModel = DataContext as ComparisonVM;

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
            var plot = SystemsPlot.Plot;
            plot.Clear();

            var systems = _viewModel?.Systems.ToList() ?? [];
            if (systems.Count == 0)
            {
                PlotTheme.Apply(plot);
                SystemsPlot.Refresh();
                return;
            }

            // The cheapest system green, the current one amber, the others grey.
            var bars = systems.Select((x, i) => new Bar
            {
                Position = i,
                Value = x.YearlyGross,
                FillColor = x.IsCheapest ? PlotTheme.Fed : x.IsCurrent ? PlotTheme.Rce : PlotTheme.TextDim.WithAlpha(0.5),
                Size = 0.6,
                Label = $"{x.YearlyGross:N0} zł"
            }).ToList();

            var barPlot = plot.Add.Bars(bars);
            barPlot.ValueLabelStyle.ForeColor = PlotTheme.Text;
            barPlot.ValueLabelStyle.FontName = "Bahnschrift";

            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                Enumerable.Range(0, systems.Count).Select(x => (double)x).ToArray(),
                systems.Select(x => x.ShortName).ToArray());

            PlotTheme.Apply(plot);
            plot.Axes.Margins(bottom: 0, top: 0.15);
            plot.Axes.AutoScale();
            SystemsPlot.Refresh();
        }
    }
}
