using System.Windows;
using System.Windows.Controls;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.UI.Theme;
using ScottPlot;

namespace ProsumentEneaItmTool.UI.CustomControls
{
    /// <summary>
    /// Bills of the settlement periods with the tariff and settlement settings, and the forecast of the period in progress.
    /// </summary>
    public partial class BillingView : UserControl
    {
        private BillingVM? _viewModel;

        public BillingView()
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

            _viewModel = DataContext as BillingVM;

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
            var plot = ForecastPlot.Plot;
            plot.Clear();

            if (_viewModel?.Chart is not { } chart || chart.Days.Length == 0)
            {
                PlotTheme.Apply(plot);
                ForecastPlot.Refresh();
                return;
            }

            var colorA = PlotTheme.Consumed;
            var colorB = chart.InMoney ? PlotTheme.Rce : PlotTheme.Fed;
            var nameA = chart.InMoney ? "Koszt energii" : "Pobrana";
            var nameB = chart.InMoney ? "Depozyt" : "Opust do wykorzystania";

            var xs = chart.Days.Select(x => x.ToOADate()).ToArray();
            var actual = chart.ActualDays;

            // Forecast from the last day with data: band of the past years and their average (dashed).
            var from = Math.Max(0, actual - 1);
            if (from < xs.Length - 1)
            {
                var fxs = xs[from..];
                AddBand(plot, fxs, chart.MinA[from..], chart.MaxA[from..], colorA);
                AddBand(plot, fxs, chart.MinB[from..], chart.MaxB[from..], colorB);
                AddLine(plot, fxs, chart.MeanA[from..], colorA, dashed: true, legend: null);
                AddLine(plot, fxs, chart.MeanB[from..], colorB, dashed: true, legend: null);
            }

            if (actual > 0)
            {
                AddLine(plot, xs[..actual], chart.MeanA[..actual], colorA, dashed: false, legend: nameA);
                AddLine(plot, xs[..actual], chart.MeanB[..actual], colorB, dashed: false, legend: nameB);

                var dataEnd = plot.Add.VerticalLine(xs[actual - 1], 1, PlotTheme.TextDim.WithAlpha(0.6), LinePattern.Dotted);
                dataEnd.LegendText = "koniec danych";
            }

            var forecastLegend = plot.Add.ScatterLine(new[] { xs[0] }, new[] { chart.MeanA[0] }, PlotTheme.TextDim);
            forecastLegend.LinePattern = LinePattern.Dashed;
            forecastLegend.LegendText = "prognoza: średnia i zakres lat";
            forecastLegend.IsVisible = from < xs.Length - 1;

            plot.Axes.DateTimeTicksBottom();
            plot.ShowLegend(Alignment.UpperLeft);
            PlotTheme.Apply(plot);
            plot.Axes.AutoScale();
            ForecastPlot.Refresh();
        }

        private static void AddBand(Plot plot, double[] xs, double[] min, double[] max, Color color)
        {
            var band = plot.Add.FillY(xs, min, max);
            band.FillColor = color.WithAlpha(0.18);
            band.LineColor = Colors.Transparent;
        }

        private static void AddLine(Plot plot, double[] xs, double[] ys, Color color, bool dashed, string? legend)
        {
            var line = plot.Add.ScatterLine(xs, ys, color);
            line.LineWidth = 2;
            if (dashed)
            {
                line.LinePattern = LinePattern.Dashed;
            }

            if (legend is not null)
            {
                line.LegendText = legend;
            }
        }
    }
}
