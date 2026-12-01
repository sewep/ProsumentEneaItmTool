using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Shifting
{
    /// <summary>
    /// Bills before and after moving the load, and the average day.
    /// </summary>
    public class ShiftComparison
    {
        public BillingResult Baseline { get; init; } = new();

        public BillingResult Shifted { get; init; } = new();

        public ShiftRun Run { get; init; } = new();

        public double Years { get; init; }

        /// <summary>
        /// Gross bills before minus after, per year of data, zł.
        /// </summary>
        public double YearlySavings { get; init; }

        public double MovedPerYear => Run.MovedKwh / Years;

        public double OnSurplusPerYear => Run.OnSurplusKwh / Years;

        public double TakenLessPerYear { get; init; }

        /// <summary>
        /// Average energy taken from the grid in each hour of the day, kWh: before and after the shift.
        /// </summary>
        public double[] TakenByHourBefore { get; init; } = new double[24];

        public double[] TakenByHourAfter { get; init; } = new double[24];

        /// <summary>
        /// Average energy fed to the grid in each hour of the day, kWh: before and after the shift.
        /// </summary>
        public double[] FedByHourBefore { get; init; } = new double[24];

        public double[] FedByHourAfter { get; init; } = new double[24];
    }

    public static class ShiftCalculator
    {
        /// <param name="records">Hourly records ordered by date.</param>
        /// <param name="inputFor">Billing input for the given records: settings, prices and the deposit of those records.</param>
        public static ShiftComparison? Compare(
            IReadOnlyList<ImportFileRecord> records,
            Func<IReadOnlyList<ImportFileRecord>, BillingInput> inputFor,
            ShiftSettings settings)
        {
            if (records.Count == 0)
            {
                return null;
            }

            var first = BillingCalculator.HourStart(records[0].Date);
            var last = BillingCalculator.HourStart(records[^1].Date).AddHours(1);
            var years = Math.Max((last - first).TotalDays / 365.25, 1.0 / 365.25);

            var run = LoadShifter.Shift(records, settings);
            var baseline = BillingCalculator.Calculate(inputFor(records));
            var shifted = BillingCalculator.Calculate(inputFor(run.Records));

            return new ShiftComparison
            {
                Baseline = baseline,
                Shifted = shifted,
                Run = run,
                Years = years,
                YearlySavings = (baseline.Periods.Sum(x => x.Gross) - shifted.Periods.Sum(x => x.Gross)) / years,
                TakenLessPerYear = (records.Sum(x => x.TakenVolumeAfterBanancing) - run.Records.Sum(x => x.TakenVolumeAfterBanancing)) / years,
                TakenByHourBefore = AverageDay(records, x => x.TakenVolumeAfterBanancing),
                TakenByHourAfter = AverageDay(run.Records, x => x.TakenVolumeAfterBanancing),
                FedByHourBefore = AverageDay(records, x => x.FedVolumeAfterBanancing),
                FedByHourAfter = AverageDay(run.Records, x => x.FedVolumeAfterBanancing)
            };
        }

        /// <summary>
        /// Average of each clock hour over all days, kWh.
        /// </summary>
        public static double[] AverageDay(IReadOnlyList<ImportFileRecord> records, Func<ImportFileRecord, double> value)
        {
            var sums = new double[24];
            var counts = new int[24];
            foreach (var record in records)
            {
                var hour = record.Date.Hour;
                sums[hour] += value(record);
                counts[hour]++;
            }

            return sums.Select((sum, i) => counts[i] > 0 ? sum / counts[i] : 0).ToArray();
        }
    }
}
