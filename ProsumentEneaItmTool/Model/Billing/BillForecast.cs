using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.Billing
{
    /// <summary>
    /// The period in progress settled with the missing hours taken from one past year.
    /// </summary>
    public class ForecastScenario
    {
        public string Label { get; init; } = string.Empty;

        /// <summary>
        /// The whole period settled at its reading: real data plus the forecast hours.
        /// </summary>
        public BillPeriod Period { get; init; } = new();

        /// <summary>
        /// Forecast hours, from the end of the data to the reading.
        /// </summary>
        public IReadOnlyList<ImportFileRecord> ForecastRecords { get; init; } = [];

        /// <summary>
        /// Net-billing: deposit value of the forecast days, zł.
        /// </summary>
        public IReadOnlyDictionary<DateTime, double> ForecastDeposit { get; init; } = new Dictionary<DateTime, double>();
    }

    /// <summary>
    /// Expected bill of the period in progress at its reading.
    /// </summary>
    public class BillForecast
    {
        /// <summary>
        /// The period in progress from the real data only.
        /// </summary>
        public BillPeriod Actual { get; init; } = new();

        public List<ForecastScenario> Scenarios { get; init; } = [];

        /// <summary>
        /// No past year covers the missing hours; they come from the average profile of all data.
        /// </summary>
        public bool IsApproximate { get; init; }

        public double MinGross => Scenarios.Min(x => x.Period.Gross);

        public double MaxGross => Scenarios.Max(x => x.Period.Gross);

        public double MeanGross => Scenarios.Average(x => x.Period.Gross);
    }

    /// <summary>
    /// Forecasts the bill of the period in progress: the hours from the end of the data to the reading are taken
    /// from the same hours one, two and three years earlier (one scenario per year), then the period is settled
    /// as usual. Prices: the newest price set continues.
    /// </summary>
    public static class BillForecaster
    {
        public const int MaxYearsBack = 3;

        /// <summary>
        /// A past year is used when it has at least this share of the missing hours; the rest comes from the average profile.
        /// </summary>
        public const double MinCoverage = 0.9;

        private readonly record struct Energy(double Taken, double Fed);

        /// <summary>
        /// Null when no period is in progress (the data ends at a reading) or there is no data.
        /// </summary>
        public static BillForecast? Forecast(BillingInput input, BillingResult actual)
        {
            var current = actual.Periods.LastOrDefault();
            if (current is null || current.IsComplete)
            {
                return null;
            }

            var byHour = new Dictionary<DateTime, Energy>();
            foreach (var record in input.Records)
            {
                // The repeated hour of the autumn time change is added together.
                var hour = BillingCalculator.HourStart(record.Date);
                var energy = byHour.GetValueOrDefault(hour);
                byHour[hour] = new Energy(energy.Taken + record.TakenVolumeAfterBanancing, energy.Fed + record.FedVolumeAfterBanancing);
            }

            var profile = AverageProfile(byHour);
            var hours = new List<DateTime>();
            for (var hour = current.DataTo; hour < current.End; hour = hour.AddHours(1))
            {
                hours.Add(hour);
            }

            var depositPerFedKwh = DepositPerFedKwh(input, current.DataTo);
            var scenarios = new List<ForecastScenario>();

            for (var yearsBack = 1; yearsBack <= MaxYearsBack; yearsBack++)
            {
                var found = hours.Count(x => byHour.ContainsKey(x.AddYears(-yearsBack)));
                if (hours.Count == 0 || (double)found / hours.Count < MinCoverage)
                {
                    continue;
                }

                var back = yearsBack;
                var records = hours
                    .Select(x => ToRecord(x, byHour.TryGetValue(x.AddYears(-back), out var energy) ? energy : profile(x)))
                    .ToList();
                var label = $"jak {current.DataTo.AddYears(-back):dd.MM.yyyy} – {current.End.AddDays(-1).AddYears(-back):dd.MM.yyyy}";
                scenarios.Add(Settle(input, current, records, depositPerFedKwh, label));
            }

            var isApproximate = scenarios.Count == 0;
            if (isApproximate)
            {
                var records = hours.Select(x => ToRecord(x, profile(x))).ToList();
                scenarios.Add(Settle(input, current, records, depositPerFedKwh, "średni profil godzinowy z danych"));
            }

            return new BillForecast { Actual = current, Scenarios = scenarios, IsApproximate = isApproximate };
        }

        private static ForecastScenario Settle(BillingInput input, BillPeriod current, List<ImportFileRecord> forecastRecords, double depositPerFedKwh, string label)
        {
            var deposit = new Dictionary<DateTime, double>(input.DepositByDay);
            var forecastDeposit = new Dictionary<DateTime, double>();
            foreach (var day in forecastRecords.GroupBy(x => x.Date.Date))
            {
                var value = day.Sum(x => x.FedVolumeAfterBanancing) * depositPerFedKwh;
                forecastDeposit[day.Key] = value;
                deposit[day.Key] = deposit.GetValueOrDefault(day.Key) + value;
            }

            var result = BillingCalculator.Calculate(new BillingInput
            {
                Records = input.Records.Concat(forecastRecords).ToList(),
                Settings = input.Settings,
                NetMeteringCoefficient = input.NetMeteringCoefficient,
                Prices = input.Prices,
                DepositByDay = deposit
            });

            return new ForecastScenario
            {
                Label = label,
                Period = result.Periods.Single(x => x.Start == current.Start),
                ForecastRecords = forecastRecords,
                ForecastDeposit = forecastDeposit
            };
        }

        /// <summary>
        /// Net-billing: deposit value of one fed kWh in the last 12 months of data, for the forecast days without prices.
        /// </summary>
        private static double DepositPerFedKwh(BillingInput input, DateTime dataEnd)
        {
            if (input.DepositByDay.Count == 0)
            {
                return 0;
            }

            var from = dataEnd.AddYears(-1);
            var fed = input.Records
                .Where(x => x.Date >= from && input.DepositByDay.ContainsKey(x.Date.Date))
                .Sum(x => x.FedVolumeAfterBanancing);
            var value = input.DepositByDay.Where(x => x.Key >= from.Date).Sum(x => x.Value);

            return fed > 0 ? value / fed : 0;
        }

        /// <summary>
        /// Average energy of each hour of the day in each month; months without data use the average of the hour of the day.
        /// </summary>
        private static Func<DateTime, Energy> AverageProfile(Dictionary<DateTime, Energy> byHour)
        {
            var byMonthHour = byHour
                .GroupBy(x => (x.Key.Month, x.Key.Hour))
                .ToDictionary(x => x.Key, x => Average(x.Select(y => y.Value)));
            var byHourOfDay = byHour
                .GroupBy(x => x.Key.Hour)
                .ToDictionary(x => x.Key, x => Average(x.Select(y => y.Value)));

            return hour => byMonthHour.TryGetValue((hour.Month, hour.Hour), out var energy)
                ? energy
                : byHourOfDay.GetValueOrDefault(hour.Hour);
        }

        private static Energy Average(IEnumerable<Energy> values)
        {
            var list = values.ToList();
            return new Energy(list.Average(x => x.Taken), list.Average(x => x.Fed));
        }

        private static ImportFileRecord ToRecord(DateTime hourStart, Energy energy) => new()
        {
            // Enea marks the hour 12:00-13:00 as 12:59.
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = energy.Taken,
            FedVolumeAfterBanancing = energy.Fed,
            TakenVolumeBeforeBanancing = energy.Taken,
            FedVolumeBeforeBanancing = energy.Fed
        };
    }
}
