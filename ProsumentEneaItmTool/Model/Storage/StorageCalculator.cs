using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Storage
{
    /// <summary>
    /// Bills with one battery compared to the bills without it.
    /// </summary>
    public class StorageVariant
    {
        public BatterySettings Battery { get; init; } = new(0, 0, 1);

        public BatteryRun Run { get; init; } = new();

        public BillingResult Bills { get; init; } = new();

        /// <summary>
        /// Gross bills without the battery minus with it, per year of data, zł.
        /// </summary>
        public double YearlySavings { get; init; }

        public double Cost { get; init; }

        /// <summary>
        /// Years until the savings pay for the battery; null when it saves nothing.
        /// </summary>
        public double? PaybackYears => YearlySavings > 0.01 ? Cost / YearlySavings : null;

        public double CyclesPerYear { get; init; }

        /// <summary>
        /// Less energy taken from the grid per year, kWh.
        /// </summary>
        public double TakenLessPerYear { get; init; }

        /// <summary>
        /// Less energy fed to the grid per year, kWh.
        /// </summary>
        public double FedLessPerYear { get; init; }
    }

    public class StorageComparison
    {
        public BillingResult Baseline { get; init; } = new();

        public StorageVariant Selected { get; init; } = new();

        /// <summary>
        /// The same battery in other sizes, for choosing the capacity.
        /// </summary>
        public List<StorageVariant> Sizes { get; init; } = [];

        /// <summary>
        /// Length of the imported data in years; the yearly values are divided by it.
        /// </summary>
        public double Years { get; init; }

        /// <summary>
        /// Taken energy by month: without and with the selected battery, kWh.
        /// </summary>
        public List<(DateTime Month, double Without, double With)> TakenByMonth { get; init; } = [];
    }

    public static class StorageCalculator
    {
        /// <summary>
        /// Capacities in the table for choosing the size, kWh.
        /// </summary>
        public static readonly double[] Capacities = [2.5, 5, 7.5, 10, 12.5, 15, 20];

        /// <param name="records">Hourly records ordered by date.</param>
        /// <param name="inputFor">Billing input for the given records: settings, prices and the deposit of those records.</param>
        /// <param name="costPerKwh">Price of the battery per kWh of usable capacity, zł.</param>
        public static StorageComparison? Compare(
            IReadOnlyList<ImportFileRecord> records,
            Func<IReadOnlyList<ImportFileRecord>, BillingInput> inputFor,
            BatterySettings selected,
            double costPerKwh)
        {
            if (records.Count == 0)
            {
                return null;
            }

            var first = BillingCalculator.HourStart(records[0].Date);
            var last = BillingCalculator.HourStart(records[^1].Date).AddHours(1);
            var years = Math.Max((last - first).TotalDays / 365.25, 1.0 / 365.25);

            var baseline = BillingCalculator.Calculate(inputFor(records));
            var baselineGross = baseline.Periods.Sum(x => x.Gross);
            var takenWithout = records.Sum(x => x.TakenVolumeAfterBanancing);
            var fedWithout = records.Sum(x => x.FedVolumeAfterBanancing);

            StorageVariant Variant(BatterySettings battery)
            {
                var run = BatterySimulator.Simulate(records, battery);
                var bills = BillingCalculator.Calculate(inputFor(run.Records));

                return new StorageVariant
                {
                    Battery = battery,
                    Run = run,
                    Bills = bills,
                    YearlySavings = (baselineGross - bills.Periods.Sum(x => x.Gross)) / years,
                    Cost = battery.CapacityKwh * costPerKwh,
                    CyclesPerYear = run.Cycles / years,
                    TakenLessPerYear = (takenWithout - run.Records.Sum(x => x.TakenVolumeAfterBanancing)) / years,
                    FedLessPerYear = (fedWithout - run.Records.Sum(x => x.FedVolumeAfterBanancing)) / years
                };
            }

            var selectedVariant = Variant(selected);
            var sizes = Capacities
                .Append(selected.CapacityKwh)
                .Where(x => x > 0)
                .Distinct()
                .Order()
                .Select(x => Math.Abs(x - selected.CapacityKwh) < 1e-9 ? selectedVariant : Variant(selected with { CapacityKwh = x }))
                .ToList();

            var takenByMonth = records
                .Zip(selectedVariant.Run.Records)
                .GroupBy(x => new DateTime(x.First.Date.Year, x.First.Date.Month, 1))
                .Select(x => (x.Key, x.Sum(y => y.First.TakenVolumeAfterBanancing), x.Sum(y => y.Second.TakenVolumeAfterBanancing)))
                .ToList();

            return new StorageComparison
            {
                Baseline = baseline,
                Selected = selectedVariant,
                Sizes = sizes,
                Years = years,
                TakenByMonth = takenByMonth
            };
        }
    }
}
