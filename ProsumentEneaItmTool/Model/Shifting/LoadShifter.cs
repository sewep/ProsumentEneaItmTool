using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Shifting
{
    public enum ShiftTarget
    {
        /// <summary>
        /// Hours of the same day with a PV surplus; what the surplus cannot take stays where it was.
        /// </summary>
        Surplus,

        /// <summary>
        /// Fixed hours, e.g. a cheaper tariff zone.
        /// </summary>
        Window
    }

    /// <summary>
    /// A flexible load: how much energy a day is moved, from which hours, with what power and where to.
    /// Hour ranges are [start, end) on the clock and may go over midnight (22-6).
    /// </summary>
    public record ShiftSettings(double DailyKwh, double PowerKw, int FromStart, int FromEnd, ShiftTarget Target, int ToStart, int ToEnd);

    public class ShiftRun
    {
        /// <summary>
        /// Hourly records as the meter would see them after the shift.
        /// </summary>
        public List<ImportFileRecord> Records { get; init; } = [];

        public double MovedKwh { get; init; }

        /// <summary>
        /// Moved energy which used the PV surplus instead of feeding it to the grid, kWh.
        /// </summary>
        public double OnSurplusKwh { get; init; }
    }

    /// <summary>
    /// Moves a part of the energy taken from the grid to other hours of the same day, on hourly data after balancing.
    /// Load added to an hour first uses the surplus of that hour, the rest is taken from the grid.
    /// </summary>
    public static class LoadShifter
    {
        public static ShiftRun Shift(IReadOnlyList<ImportFileRecord> records, ShiftSettings settings)
        {
            var result = records.Select(Copy).ToList();
            var moved = 0.0;
            var onSurplus = 0.0;

            var days = result
                .Select((record, index) => (Hour: BillingCalculator.HourStart(record.Date), Index: index))
                .GroupBy(x => x.Hour.Date);

            foreach (var day in days)
            {
                var source = day.Where(x => IsWithin(x.Hour.Hour, settings.FromStart, settings.FromEnd)).Select(x => x.Index).ToList();
                var available = source.Sum(i => result[i].TakenVolumeAfterBanancing);
                var toMove = Math.Min(Math.Max(0, settings.DailyKwh), available);
                if (toMove <= 0)
                {
                    continue;
                }

                var targets = day
                    .Where(x => !IsWithin(x.Hour.Hour, settings.FromStart, settings.FromEnd))
                    .Where(x => settings.Target == ShiftTarget.Surplus
                        ? result[x.Index].FedVolumeAfterBanancing > 0
                        : IsWithin(x.Hour.Hour, settings.ToStart, settings.ToEnd))
                    .Select(x => x.Index)
                    .ToList();

                // The load is spread evenly over the target hours, at most the power of the device in an hour.
                var perHour = targets.Count > 0 ? Math.Min(Math.Max(0, settings.PowerKw), toMove / targets.Count) : 0;
                var placed = 0.0;

                if (settings.Target == ShiftTarget.Surplus)
                {
                    // Fill the hours with the biggest surplus first, only up to the surplus.
                    var left = toMove;
                    foreach (var i in targets.OrderByDescending(i => result[i].FedVolumeAfterBanancing))
                    {
                        var load = Math.Min(Math.Min(settings.PowerKw, result[i].FedVolumeAfterBanancing), left);
                        onSurplus += AddLoad(result[i], load);
                        placed += load;
                        left -= load;
                        if (left <= 1e-9)
                        {
                            break;
                        }
                    }
                }
                else
                {
                    foreach (var i in targets)
                    {
                        onSurplus += AddLoad(result[i], perHour);
                        placed += perHour;
                    }
                }

                // The same energy is taken away from the source hours, in proportion to what they took.
                foreach (var i in source)
                {
                    var share = result[i].TakenVolumeAfterBanancing / available;
                    var less = placed * share;
                    result[i].TakenVolumeAfterBanancing -= less;
                    result[i].TakenVolumeBeforeBanancing = Math.Max(0, result[i].TakenVolumeBeforeBanancing - less);
                }

                moved += placed;
            }

            return new ShiftRun { Records = result, MovedKwh = moved, OnSurplusKwh = onSurplus };
        }

        /// <summary>
        /// Whether the clock hour is in [start, end), also over midnight; start == end means the whole day.
        /// </summary>
        public static bool IsWithin(int hour, int start, int end)
        {
            var length = (end - start + 24) % 24;
            return length == 0 || (hour - start + 24) % 24 < length;
        }

        /// <summary>
        /// Adds load to the hour; returns how much of it used the surplus of that hour.
        /// </summary>
        private static double AddLoad(ImportFileRecord record, double load)
        {
            var fromSurplus = Math.Min(record.FedVolumeAfterBanancing, load);
            record.FedVolumeAfterBanancing -= fromSurplus;
            record.FedVolumeBeforeBanancing = Math.Max(0, record.FedVolumeBeforeBanancing - fromSurplus);
            record.TakenVolumeAfterBanancing += load - fromSurplus;
            record.TakenVolumeBeforeBanancing += load - fromSurplus;
            return fromSurplus;
        }

        private static ImportFileRecord Copy(ImportFileRecord x) => new()
        {
            Date = x.Date,
            TakenVolumeAfterBanancing = x.TakenVolumeAfterBanancing,
            FedVolumeAfterBanancing = x.FedVolumeAfterBanancing,
            TakenVolumeBeforeBanancing = x.TakenVolumeBeforeBanancing,
            FedVolumeBeforeBanancing = x.FedVolumeBeforeBanancing
        };
    }
}
