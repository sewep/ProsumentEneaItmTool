using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Analysis
{
    /// <summary>
    /// Energy of each hour of each day: row is the hour of the day (0-23), column is the day.
    /// An hour without data is <see cref="double.NaN"/>.
    /// </summary>
    public class HourDayMap
    {
        public const int HoursInDay = 24;

        private HourDayMap(DateTime[] days, double[,] taken, double[,] fed)
        {
            Days = days;
            Taken = taken;
            Fed = fed;
        }

        /// <summary>
        /// Every day from the first to the last day with data, also the days without data.
        /// </summary>
        public DateTime[] Days { get; }

        public double[,] Taken { get; }

        public double[,] Fed { get; }

        public static HourDayMap Empty { get; } = new([], new double[HoursInDay, 0], new double[HoursInDay, 0]);

        /// <summary>
        /// The repeated hour of the change to winter time is summed up; the hour skipped in spring stays empty.
        /// </summary>
        public static HourDayMap Build(IReadOnlyCollection<ImportFileRecord> records, bool beforeBalancing)
        {
            if (records.Count == 0)
            {
                return Empty;
            }

            var first = records.Min(x => x.Date).Date;
            var last = records.Max(x => x.Date).Date;
            var dayCount = (int)(last - first).TotalDays + 1;

            var days = Enumerable.Range(0, dayCount).Select(x => first.AddDays(x)).ToArray();
            var taken = EmptyMatrix(dayCount);
            var fed = EmptyMatrix(dayCount);

            foreach (var record in records)
            {
                var hour = BillingCalculator.HourStart(record.Date);
                var column = (int)(hour.Date - first).TotalDays;
                var row = hour.Hour;

                taken[row, column] = AddTo(taken[row, column], beforeBalancing ? record.TakenVolumeBeforeBanancing : record.TakenVolumeAfterBanancing);
                fed[row, column] = AddTo(fed[row, column], beforeBalancing ? record.FedVolumeBeforeBanancing : record.FedVolumeAfterBanancing);
            }

            return new HourDayMap(days, taken, fed);
        }

        /// <summary>
        /// Fed minus taken: positive is a surplus sent to the grid, negative is taking from the grid.
        /// </summary>
        public double[,] Balance()
        {
            var balance = new double[HoursInDay, Days.Length];
            for (var row = 0; row < HoursInDay; row++)
            {
                for (var column = 0; column < Days.Length; column++)
                {
                    balance[row, column] = Fed[row, column] - Taken[row, column];
                }
            }

            return balance;
        }

        private static double[,] EmptyMatrix(int dayCount)
        {
            var matrix = new double[HoursInDay, dayCount];
            for (var row = 0; row < HoursInDay; row++)
            {
                for (var column = 0; column < dayCount; column++)
                {
                    matrix[row, column] = double.NaN;
                }
            }

            return matrix;
        }

        private static double AddTo(double current, double value) => double.IsNaN(current) ? value : current + value;
    }
}
