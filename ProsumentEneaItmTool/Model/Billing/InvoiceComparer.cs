using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.Billing
{
    /// <summary>
    /// An invoice next to the values calculated from the imported data for the same period.
    /// </summary>
    public class InvoiceComparison
    {
        public required Invoice Invoice { get; init; }

        /// <summary>
        /// Energy taken in the period by the data (after balancing), kWh.
        /// </summary>
        public double DataConsumedKwh { get; init; }

        /// <summary>
        /// Energy fed in the period by the data (after balancing), kWh.
        /// </summary>
        public double DataFedKwh { get; init; }

        /// <summary>
        /// Part of the hours of the period with data, from 0 to 1.
        /// </summary>
        public double Coverage { get; init; }

        /// <summary>
        /// Bill calculated for exactly the invoiced period, or null when the period is not whole months
        /// (the settlement can only be calculated for periods of whole months).
        /// </summary>
        public BillPeriod? Calculated { get; init; }

        /// <summary>
        /// One hour less is still complete: the night of the change to summer time.
        /// </summary>
        public bool HasAllData => Coverage >= 1 - 1.0 / ((Invoice.End - Invoice.From.Date).TotalHours);
    }

    public static class InvoiceComparer
    {
        /// <summary>
        /// Longest period the bill is calculated for.
        /// </summary>
        public const int MaxMonths = 12;

        /// <param name="records">All imported records ordered by date.</param>
        /// <param name="inputFor">Billing input for all the records with the readings every given months from the given day.</param>
        public static InvoiceComparison Compare(Invoice invoice, IReadOnlyList<ImportFileRecord> records, Func<DateTime, int, BillingInput> inputFor)
        {
            var from = invoice.From.Date;
            var end = invoice.End;

            var inPeriod = records.Where(x => BillingCalculator.HourStart(x.Date) >= from && BillingCalculator.HourStart(x.Date) < end).ToList();
            var hoursWithData = inPeriod.Select(x => BillingCalculator.HourStart(x.Date)).Distinct().Count();
            var hoursInPeriod = (end - from).TotalHours;

            BillPeriod? calculated = null;
            if (WholeMonths(from, end) is int months && inPeriod.Count > 0)
            {
                var result = BillingCalculator.Calculate(inputFor(from, months));
                calculated = result.Periods.FirstOrDefault(x => x.Start == from && x.End == end);
            }

            return new InvoiceComparison
            {
                Invoice = invoice,
                DataConsumedKwh = inPeriod.Sum(x => x.TakenVolumeAfterBanancing),
                DataFedKwh = inPeriod.Sum(x => x.FedVolumeAfterBanancing),
                Coverage = hoursInPeriod > 0 ? Math.Min(1, hoursWithData / hoursInPeriod) : 0,
                Calculated = calculated
            };
        }

        /// <summary>
        /// Number of months when the period is whole months (1 to 12), otherwise null.
        /// </summary>
        public static int? WholeMonths(DateTime from, DateTime end)
        {
            for (var months = 1; months <= MaxMonths; months++)
            {
                if (from.AddMonths(months) == end)
                {
                    return months;
                }
            }

            return null;
        }
    }
}
