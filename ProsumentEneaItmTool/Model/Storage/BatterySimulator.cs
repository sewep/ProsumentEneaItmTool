using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.Storage
{
    /// <summary>
    /// Home battery: usable capacity, charging and discharging power, round-trip efficiency (0-1).
    /// </summary>
    public record BatterySettings(double CapacityKwh, double PowerKw, double RoundTripEfficiency);

    public class BatteryRun
    {
        /// <summary>
        /// Hourly records as the meter would see them with the battery.
        /// </summary>
        public List<ImportFileRecord> Records { get; init; } = [];

        /// <summary>
        /// Energy taken from the surplus into the battery, kWh.
        /// </summary>
        public double ChargedKwh { get; init; }

        /// <summary>
        /// Energy given by the battery to the home, kWh.
        /// </summary>
        public double DischargedKwh { get; init; }

        /// <summary>
        /// Full cycles: discharged energy divided by the capacity.
        /// </summary>
        public double Cycles { get; init; }
    }

    /// <summary>
    /// Simulates a battery on hourly data after balancing: a surplus hour charges the battery, an hour of taking
    /// from the grid is covered from the battery first. The battery is empty at the start and is not charged from the grid.
    /// Changes inside an hour are not visible in hourly data.
    /// </summary>
    public static class BatterySimulator
    {
        public static BatteryRun Simulate(IReadOnlyList<ImportFileRecord> records, BatterySettings battery)
        {
            var capacity = Math.Max(0, battery.CapacityKwh);
            var power = Math.Max(0, battery.PowerKw);
            // Losses split equally between charging and discharging.
            var oneWay = Math.Sqrt(Math.Clamp(battery.RoundTripEfficiency, 0.01, 1));

            var stored = 0.0;
            var charged = 0.0;
            var discharged = 0.0;
            var result = new List<ImportFileRecord>(records.Count);

            foreach (var record in records)
            {
                var fed = record.FedVolumeAfterBanancing;
                var taken = record.TakenVolumeAfterBanancing;

                if (fed > 0 && capacity > 0)
                {
                    var charge = Math.Min(Math.Min(fed, power), (capacity - stored) / oneWay);
                    stored += charge * oneWay;
                    fed -= charge;
                    charged += charge;
                }

                if (taken > 0 && stored > 0)
                {
                    var discharge = Math.Min(Math.Min(taken, power), stored * oneWay);
                    stored -= discharge / oneWay;
                    taken -= discharge;
                    discharged += discharge;
                }

                result.Add(new ImportFileRecord
                {
                    Date = record.Date,
                    FedVolumeAfterBanancing = fed,
                    TakenVolumeAfterBanancing = taken,
                    FedVolumeBeforeBanancing = record.FedVolumeBeforeBanancing - (record.FedVolumeAfterBanancing - fed),
                    TakenVolumeBeforeBanancing = record.TakenVolumeBeforeBanancing - (record.TakenVolumeAfterBanancing - taken)
                });
            }

            return new BatteryRun
            {
                Records = result,
                ChargedKwh = charged,
                DischargedKwh = discharged,
                Cycles = capacity > 0 ? discharged / capacity : 0
            };
        }
    }
}
