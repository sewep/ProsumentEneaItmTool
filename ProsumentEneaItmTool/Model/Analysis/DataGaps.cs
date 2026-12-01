using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Analysis
{
    public enum DataGapKind
    {
        /// <summary>
        /// Hours without any record.
        /// </summary>
        Missing,

        /// <summary>
        /// Hours with nothing taken and nothing fed: a house always takes something, so it is usually a power cut
        /// or a break in the work of the meter.
        /// </summary>
        Zeros
    }

    /// <summary>
    /// Hours from <see cref="From"/> (inclusive) to <see cref="To"/> (exclusive).
    /// </summary>
    public record DataGap(DataGapKind Kind, DateTime From, DateTime To)
    {
        public int Hours => (int)(To - From).TotalHours;
    }

    public static class DataGaps
    {
        /// <summary>
        /// Shorter runs of zeros are left out, they happen also with a working meter.
        /// </summary>
        public const int MinZeroHours = 3;

        /// <summary>
        /// Missing hours and runs of zero readings in the whole data, in order.
        /// The hour skipped at the change to summer time is not missing; the repeated hour in autumn is not reported.
        /// </summary>
        public static List<DataGap> Find(IEnumerable<ImportFileRecord> records)
        {
            var ordered = records
                .Select(x => (Hour: BillingCalculator.HourStart(x.Date), Record: x))
                .OrderBy(x => x.Hour)
                .ToList();

            if (ordered.Count == 0)
            {
                return [];
            }

            return FindMissing(ordered.Select(x => x.Hour).ToHashSet(), ordered[0].Hour, ordered[^1].Hour)
                .Concat(FindZeros(ordered))
                .OrderBy(x => x.From)
                .ToList();
        }

        private static IEnumerable<DataGap> FindMissing(HashSet<DateTime> hours, DateTime first, DateTime last)
        {
            DateTime? gapStart = null;
            var skippedSummerHour = new HashSet<DateTime>();

            for (var hour = first; hour <= last; hour = hour.AddHours(1))
            {
                var missing = !hours.Contains(hour);
                if (missing && IsSummerTimeChange(hour) && skippedSummerHour.Add(hour.Date))
                {
                    // One hour of this night does not exist on the clock.
                    missing = false;
                }

                if (missing)
                {
                    gapStart ??= hour;
                }
                else if (gapStart is not null)
                {
                    yield return new DataGap(DataGapKind.Missing, gapStart.Value, hour);
                    gapStart = null;
                }
            }

            // The last hour always has data, so a gap is always closed inside the loop.
        }

        private static IEnumerable<DataGap> FindZeros(List<(DateTime Hour, ImportFileRecord Record)> ordered)
        {
            var runStart = -1;
            for (var i = 0; i <= ordered.Count; i++)
            {
                var isZero = i < ordered.Count
                    && ordered[i].Record.TakenVolumeBeforeBanancing == 0
                    && ordered[i].Record.FedVolumeBeforeBanancing == 0;

                if (isZero)
                {
                    if (runStart < 0)
                    {
                        runStart = i;
                    }

                    continue;
                }

                if (runStart >= 0)
                {
                    var from = ordered[runStart].Hour;
                    var to = ordered[i - 1].Hour.AddHours(1);
                    if ((to - from).TotalHours >= MinZeroHours)
                    {
                        yield return new DataGap(DataGapKind.Zeros, from, to);
                    }

                    runStart = -1;
                }
            }
        }

        /// <summary>
        /// The night of the last Sunday of March, when the clock is moved from 2:00 to 3:00.
        /// Depending on how the hours are labelled, the skipped one is the 1st or the 2nd hour of the day.
        /// </summary>
        private static bool IsSummerTimeChange(DateTime hour)
        {
            return hour.Month == 3
                && hour.DayOfWeek == DayOfWeek.Sunday
                && hour.Day > 31 - 7
                && hour.Hour is 1 or 2;
        }
    }
}
