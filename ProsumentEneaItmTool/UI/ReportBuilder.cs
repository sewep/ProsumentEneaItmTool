using System.Globalization;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Report;
using ProsumentEneaItmTool.UI.Theme;
using ScottPlot;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// What the report needs from the application, copied on the UI thread.
    /// </summary>
    internal record ReportInput(
        DateTime RangeFrom,
        DateTime RangeTo,
        IReadOnlyList<ImportFileRecord> Records,
        CalculationEnergyResults Totals,
        string BillingSettingsText,
        IReadOnlyList<ReportReadout> BillingReadouts,
        IReadOnlyList<BillPeriod> Periods,
        bool IsNetMetering,
        IReadOnlyList<InvoiceComparison> Invoices,
        IReadOnlyList<DataGap> Gaps);

    /// <summary>
    /// Prepares the data of the PDF report and draws its charts. Does not use WPF, so it can run off the UI thread.
    /// </summary>
    internal static class ReportBuilder
    {
        // Size of the chart images in pixels; drawn at twice the scale, so the text is as large as on a 850 px wide chart.
        // Three charts of this shape and their captions fit on one A4 page.
        private const int ChartWidth = 1700;
        private const int ChartHeight = 600;
        private const float ChartScale = 2;

        private static readonly CultureInfo _culture = CultureInfo.GetCultureInfo("pl-PL");

        public static ReportData Build(ReportInput input)
        {
            var months = MonthlyEnergy.Aggregate(input.Records);
            var map = HourDayMap.Build(input.Records, beforeBalancing: false);
            var profile = DailyProfile.Build(map, ProfileDays.All);
            var years = YearOverYear.Build(months);
            var balance = new AnalysisPlotOptions(BeforeBalancing: false, EnergyValue.Balance, PlotTheme.Light);

            return new ReportData
            {
                GeneratedAt = DateTime.Now,
                RangeFrom = input.RangeFrom,
                RangeTo = input.RangeTo,
                EnergyReadouts = EnergyReadouts(input.Totals),
                Months = months,
                MonthsChart = months.Count > 0 ? Render(plot => AnalysisPlots.DrawMonths(plot, months, balance)) : null,
                MapChart = map.Days.Length > 0 ? Render(plot => AnalysisPlots.DrawMap(plot, map, balance)) : null,
                ProfileChart = profile.Any(x => x.Days > 0) ? Render(plot => AnalysisPlots.DrawProfile(plot, profile, balance)) : null,
                YearsChart = years.Count > 0 ? Render(plot => AnalysisPlots.DrawYears(plot, years, balance)) : null,
                BillingSettingsText = input.BillingSettingsText,
                BillingReadouts = input.BillingReadouts,
                Periods = input.Periods,
                IsNetMetering = input.IsNetMetering,
                Invoices = input.Invoices,
                Gaps = input.Gaps
            };
        }

        /// <summary>
        /// The same values as the strip at the top of the main window.
        /// </summary>
        public static IReadOnlyList<ReportReadout> EnergyReadouts(CalculationEnergyResults totals) =>
        [
            new("WYSŁANA", $"{totals.FedAfterBalancing.ToString("N0", _culture)} kWh", $"przed bil. {totals.FedBeforeBalancing.ToString("N0", _culture)}"),
            new("POBRANA", $"{totals.ConsumedAfterBalancing.ToString("N0", _culture)} kWh", $"przed bil. {totals.ConsumedBeforeBalancing.ToString("N0", _culture)}"),
            new("RÓŻNICA", $"{totals.DifferenceAfterBalancing.ToString("N0", _culture)} kWh", "wysłana minus pobrana"),
            new("PO OPUŚCIE", $"{totals.FreeToUseAfterBalancing.ToString("N0", _culture)} kWh", "wysłana × współczynnik − pobrana"),
        ];

        private static byte[] Render(Action<Plot> draw)
        {
            var plot = new Plot();
            draw(plot);
            plot.ScaleFactor = ChartScale;
            return plot.GetImageBytes(ChartWidth, ChartHeight, ImageFormat.Png);
        }
    }
}
