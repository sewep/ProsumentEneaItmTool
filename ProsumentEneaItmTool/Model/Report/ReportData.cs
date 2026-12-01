using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Report
{
    /// <summary>
    /// One value of a summary strip, e.g. "POBRANA", "23 115 kWh", "przed bil. 24 515".
    /// </summary>
    public record ReportReadout(string Label, string Value, string Sub);

    /// <summary>
    /// Everything the PDF report shows, collected before it is written.
    /// </summary>
    public class ReportData
    {
        public DateTime GeneratedAt { get; init; }

        /// <summary>
        /// The date range selected in the application (inclusive days).
        /// </summary>
        public DateTime RangeFrom { get; init; }

        public DateTime RangeTo { get; init; }

        /// <summary>
        /// Totals of the selected range.
        /// </summary>
        public IReadOnlyList<ReportReadout> EnergyReadouts { get; init; } = [];

        public IReadOnlyList<MonthEnergy> Months { get; init; } = [];

        /// <summary>
        /// PNG images of the charts, null when there is nothing to draw.
        /// </summary>
        public byte[]? MonthsChart { get; init; }

        public byte[]? MapChart { get; init; }

        public byte[]? ProfileChart { get; init; }

        public byte[]? YearsChart { get; init; }

        /// <summary>
        /// Settlement system, tariff and periods, one line.
        /// </summary>
        public string BillingSettingsText { get; init; } = string.Empty;

        public IReadOnlyList<ReportReadout> BillingReadouts { get; init; } = [];

        /// <summary>
        /// Settlement periods of all data, newest first.
        /// </summary>
        public IReadOnlyList<BillPeriod> Periods { get; init; } = [];

        public bool IsNetMetering { get; init; } = true;

        public IReadOnlyList<InvoiceComparison> Invoices { get; init; } = [];

        /// <summary>
        /// Missing hours and runs of zeros in all data.
        /// </summary>
        public IReadOnlyList<DataGap> Gaps { get; init; } = [];
    }
}
