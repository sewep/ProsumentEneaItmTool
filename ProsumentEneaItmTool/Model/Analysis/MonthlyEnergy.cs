using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Analysis
{
    /// <summary>
    /// Energy of one calendar month.
    /// </summary>
    /// <param name="Month">First day of the month.</param>
    /// <param name="Hours">Number of different hours with data.</param>
    public record MonthEnergy(
        DateTime Month,
        double TakenAfterBalancing,
        double FedAfterBalancing,
        double TakenBeforeBalancing,
        double FedBeforeBalancing,
        int Hours)
    {
        public int HoursInMonth => DateTime.DaysInMonth(Month.Year, Month.Month) * 24;

        /// <summary>
        /// Part of the month covered by data, from 0 to 1.
        /// </summary>
        public double Coverage => Math.Min(1.0, (double)Hours / HoursInMonth);

        /// <summary>
        /// One hour less is still complete: the day of the change to summer time has 23 hours.
        /// </summary>
        public bool IsComplete => Hours >= HoursInMonth - 1;
    }

    public static class MonthlyEnergy
    {
        /// <summary>
        /// Sums hourly records to calendar months, in order. Months without any record are not returned.
        /// </summary>
        public static List<MonthEnergy> Aggregate(IEnumerable<ImportFileRecord> records)
        {
            return records
                .GroupBy(x => new DateTime(x.Date.Year, x.Date.Month, 1))
                .OrderBy(x => x.Key)
                .Select(month => new MonthEnergy(
                    month.Key,
                    month.Sum(x => x.TakenVolumeAfterBanancing),
                    month.Sum(x => x.FedVolumeAfterBanancing),
                    month.Sum(x => x.TakenVolumeBeforeBanancing),
                    month.Sum(x => x.FedVolumeBeforeBanancing),
                    month.Select(x => BillingCalculator.HourStart(x.Date)).Distinct().Count()))
                .ToList();
        }
    }
}
