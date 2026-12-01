using System.Windows;
using System.Windows.Controls;
using ProsumentEneaItmTool.UI.Theme;
using ScottPlot;

namespace ProsumentEneaItmTool.UI.CustomControls
{
    /// <summary>
    /// Moving a flexible load to other hours: parameters, savings and the average day.
    /// </summary>
    public partial class ShiftView : UserControl
    {
        private ShiftVM? _viewModel;

        public ShiftView()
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

            _viewModel = DataContext as ShiftVM;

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
            var plot = DayPlot.Plot;
            plot.Clear();

            if (_viewModel?.Comparison is not { } comparison)
            {
                PlotTheme.Apply(plot);
                DayPlot.Refresh();
                return;
            }

            // Hour h covers h:00-h+1:00, drawn as a step; the last value is repeated at 24:00 to close the day.
            var hours = Enumerable.Range(0, 25).Select(x => (double)x).ToArray();

            void Line(double[] values, Color color, bool before, string legend)
            {
                var line = plot.Add.Scatter(hours, values.Append(values[^1]).ToArray(), before ? color.WithAlpha(0.55) : color);
                line.ConnectStyle = ConnectStyle.StepHorizontal;
                line.MarkerSize = 0;
                line.LineWidth = before ? 1.5f : 2.2f;
                line.LinePattern = before ? LinePattern.Dashed : LinePattern.Solid;
                line.LegendText = legend;
            }

            Line(comparison.TakenByHourBefore, PlotTheme.Consumed, before: true, "pobór przed");
            Line(comparison.TakenByHourAfter, PlotTheme.Consumed, before: false, "pobór po");
            Line(comparison.FedByHourBefore, PlotTheme.Fed, before: true, "oddawanie przed");
            Line(comparison.FedByHourAfter, PlotTheme.Fed, before: false, "oddawanie po");

            plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(
                Enumerable.Range(0, 9).Select(x => x * 3.0).ToArray(),
                Enumerable.Range(0, 9).Select(x => $"{x * 3}:00").ToArray());

            plot.ShowLegend(Alignment.UpperLeft);
            PlotTheme.Apply(plot);
            plot.Axes.SetLimitsX(0, 24);
            plot.Axes.AutoScaleY();
            plot.Axes.Margins(bottom: 0);
            DayPlot.Refresh();
        }
    }
}
