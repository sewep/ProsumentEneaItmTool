using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.NetBilling;

namespace ProsumentEneaItmTool.Model.Comparison
{
    public enum ComparisonWindow
    {
        /// <summary>
        /// The last 12 months of the imported data.
        /// </summary>
        LastYear,

        /// <summary>
        /// All imported data.
        /// </summary>
        All
    }

    public enum SettlementOption
    {
        NetMetering,
        NetBillingRce,
        NetBillingRcem,
        NetBillingDynamic
    }

    /// <summary>
    /// Bills of the compared range in one settlement system.
    /// </summary>
    public class SystemResult
    {
        public SettlementOption Option { get; init; }

        public BillingResult Bills { get; init; } = new();

        /// <summary>
        /// The system set in the Rachunek tab.
        /// </summary>
        public bool IsCurrent { get; init; }

        /// <summary>
        /// Share of the energy (fed for the deposit, taken for the dynamic price) without a market price, 0-1.
        /// Those hours have no deposit value or use the price list.
        /// </summary>
        public double MissingPriceShare { get; init; }

        public double Gross => Bills.Periods.Sum(x => x.Gross);

        public double EnergyCost => Bills.Periods.Sum(x => x.EnergyCost);

        public double DepositUsed => Bills.Periods.Sum(x => x.DepositUsed);

        public double DistributionCost => Bills.Periods.Sum(x => x.NetworkVariableCost + x.OtherVariableCost);

        public double FixedCost => Bills.Periods.Sum(x => x.FixedCost);

        public double Vat => Bills.Periods.Sum(x => x.Vat);

        public double ToPayKwh => Bills.Periods.Sum(x => x.ToPayKwh);

        /// <summary>
        /// Net-metering surplus lost in the range, kWh.
        /// </summary>
        public double ExpiredKwh => Bills.Periods.Sum(x => x.ExpiredKwh);

        /// <summary>
        /// Net-billing deposit lost in the range, zł.
        /// </summary>
        public double DepositExpired => Bills.Periods.Sum(x => x.DepositExpired);
    }

    public class SystemComparison
    {
        public List<SystemResult> Systems { get; init; } = [];

        public DateTime From { get; init; }

        /// <summary>
        /// Exclusive end of the compared data.
        /// </summary>
        public DateTime To { get; init; }

        public double Years => Math.Max((To - From).TotalDays / 365.25, 1.0 / 365.25);
    }

    public class ComparisonInput
    {
        /// <summary>
        /// Hourly records ordered by date.
        /// </summary>
        public IReadOnlyList<ImportFileRecord> Records { get; init; } = [];

        public BillingSettings Settings { get; init; } = new();

        public IReadOnlyList<TariffPrices> Prices { get; init; } = [];

        public double NetMeteringCoefficient { get; init; } = 0.8;

        public double DepositCoefficient { get; init; } = NetBillingCalculator.DefaultDepositCoefficient;

        /// <summary>
        /// RCE by the start of the hour, zł/MWh.
        /// </summary>
        public IReadOnlyDictionary<DateTime, double> RceByHour { get; init; } = new Dictionary<DateTime, double>();

        /// <summary>
        /// RCEm by the first day of the month, zł/MWh.
        /// </summary>
        public IReadOnlyDictionary<DateTime, double> RcemByMonth { get; init; } = new Dictionary<DateTime, double>();

        /// <summary>
        /// Dynamic tariff: seller's margin and excise added to the market price, zł/kWh.
        /// </summary>
        public double DynamicMargin { get; init; } = 0.08;

        public ComparisonWindow Window { get; init; } = ComparisonWindow.LastYear;
    }

    /// <summary>
    /// Settles the same data with the same tariff in each settlement system.
    /// The dynamic tariff uses the hourly RCE as the market price, plus the margin.
    /// </summary>
    public static class SystemComparer
    {
        public static SystemComparison? Compare(ComparisonInput input)
        {
            if (input.Records.Count == 0)
            {
                return null;
            }

            var to = BillingCalculator.HourStart(input.Records[^1].Date).AddHours(1);
            var records = input.Window == ComparisonWindow.LastYear
                ? input.Records.Where(x => BillingCalculator.HourStart(x.Date) >= to.AddYears(-1)).ToList()
                : input.Records.ToList();
            var from = BillingCalculator.HourStart(records[0].Date);

            var deposit = NetBillingCalculator.Calculate(records, input.RceByHour, input.RcemByMonth, Aggregation.Day, input.DepositCoefficient);
            var fed = deposit.Total.FedKwh;
            var taken = records.Sum(x => x.TakenVolumeAfterBanancing);
            var takenWithoutRce = records
                .Where(x => !input.RceByHour.ContainsKey(BillingCalculator.HourStart(x.Date)))
                .Sum(x => x.TakenVolumeAfterBanancing);

            double Share(double part, double whole) => whole > 0 ? part / whole : 0;

            SystemResult Settle(SettlementOption option)
            {
                var settings = input.Settings.Copy();
                settings.System = option == SettlementOption.NetMetering ? SettlementSystem.NetMetering : SettlementSystem.NetBilling;

                var useRcem = option == SettlementOption.NetBillingRcem;
                var depositByDay = option == SettlementOption.NetMetering
                    ? new Dictionary<DateTime, double>()
                    : deposit.Periods.ToDictionary(x => x.Time, x => useRcem ? x.ValueRcem : x.ValueRce);

                Func<DateTime, double?>? dynamicPrice = option == SettlementOption.NetBillingDynamic
                    ? hour => input.RceByHour.TryGetValue(hour, out var rce) ? rce / 1000 + input.DynamicMargin : null
                    : null;

                var bills = BillingCalculator.Calculate(new BillingInput
                {
                    Records = records,
                    Settings = settings,
                    NetMeteringCoefficient = input.NetMeteringCoefficient,
                    Prices = input.Prices,
                    DepositByDay = depositByDay,
                    EnergyPriceAt = dynamicPrice
                });

                var missing = option switch
                {
                    SettlementOption.NetBillingRce => Share(deposit.Total.FedWithoutRceKwh, fed),
                    SettlementOption.NetBillingRcem => Share(deposit.Total.FedWithoutRcemKwh, fed),
                    SettlementOption.NetBillingDynamic => Math.Max(Share(deposit.Total.FedWithoutRceKwh, fed), Share(takenWithoutRce, taken)),
                    _ => 0
                };

                var isCurrent = option switch
                {
                    SettlementOption.NetMetering => input.Settings.System == SettlementSystem.NetMetering,
                    SettlementOption.NetBillingRce => input.Settings.System == SettlementSystem.NetBilling && input.Settings.DepositPrice == DepositPrice.Rce,
                    SettlementOption.NetBillingRcem => input.Settings.System == SettlementSystem.NetBilling && input.Settings.DepositPrice == DepositPrice.Rcem,
                    _ => false
                };

                return new SystemResult { Option = option, Bills = bills, IsCurrent = isCurrent, MissingPriceShare = missing };
            }

            return new SystemComparison
            {
                Systems = Enum.GetValues<SettlementOption>().Select(Settle).ToList(),
                From = from,
                To = to
            };
        }
    }
}
