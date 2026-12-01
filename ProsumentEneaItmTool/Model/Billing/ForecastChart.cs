using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.Billing
{
    /// <summary>
    /// Daily running totals of the period in progress: what has to be paid for (A) against what offsets it (B).
    /// Net-metering: taken energy and the surplus with the coefficient, kWh. Net-billing: energy cost and deposit, zł.
    /// </summary>
    public class ForecastChart
    {
        /// <summary>
        /// End of each day of the period.
        /// </summary>
        public DateTime[] Days { get; init; } = [];

        /// <summary>
        /// Number of days with real data; later days are forecast.
        /// </summary>
        public int ActualDays { get; init; }

        public double[] MeanA { get; init; } = [];
        public double[] MinA { get; init; } = [];
        public double[] MaxA { get; init; } = [];
        public double[] MeanB { get; init; } = [];
        public double[] MinB { get; init; } = [];
        public double[] MaxB { get; init; } = [];

        /// <summary>
        /// Surplus or deposit carried from the previous periods at the start of this one.
        /// </summary>
        public double CarriedIn { get; init; }

        public bool InMoney { get; init; }

        public static ForecastChart Build(BillingInput input, BillingResult actual, BillForecast forecast)
        {
            var period = forecast.Actual;
            var dayCount = (int)(period.End - period.Start).TotalDays;
            var netBilling = input.Settings.System == SettlementSystem.NetBilling;
            var zones = new TariffZones(input.Settings.Tariff, input.Settings.G12AfternoonStart, input.Settings.G12NightStart);
            var prices = input.Prices.OrderBy(x => x.ValidFrom).ToList();

            var previous = actual.Periods.Count > 1 ? actual.Periods[^2] : null;
            var carriedIn = netBilling ? previous?.DepositAfter ?? 0 : previous?.SurplusAfterKwh ?? 0;

            void Add(double[] a, double[] b, ImportFileRecord record)
            {
                var hour = BillingCalculator.HourStart(record.Date);
                var day = (int)(hour.Date - period.Start).TotalDays;
                if (day < 0 || day >= dayCount)
                {
                    return;
                }

                if (netBilling)
                {
                    var price = prices.Count > 0 ? BillingCalculator.PriceAt(prices, hour).EnergyPrice(zones.ZoneOf(hour)) : 0;
                    a[day] += record.TakenVolumeAfterBanancing * price;
                }
                else
                {
                    a[day] += record.TakenVolumeAfterBanancing;
                    b[day] += record.FedVolumeAfterBanancing * input.NetMeteringCoefficient;
                }
            }

            var actualA = new double[dayCount];
            var actualB = new double[dayCount];
            foreach (var record in input.Records.Where(x => x.Date >= period.Start && x.Date < period.End))
            {
                Add(actualA, actualB, record);
            }

            if (netBilling)
            {
                foreach (var (day, value) in input.DepositByDay.Where(x => x.Key >= period.Start && x.Key < period.End))
                {
                    actualB[(int)(day - period.Start).TotalDays] += value;
                }
            }

            var cumulativeA = new List<double[]>();
            var cumulativeB = new List<double[]>();
            foreach (var scenario in forecast.Scenarios)
            {
                var a = (double[])actualA.Clone();
                var b = (double[])actualB.Clone();
                foreach (var record in scenario.ForecastRecords)
                {
                    Add(a, b, record);
                }

                if (netBilling)
                {
                    foreach (var (day, value) in scenario.ForecastDeposit.Where(x => x.Key >= period.Start && x.Key < period.End))
                    {
                        b[(int)(day - period.Start).TotalDays] += value;
                    }
                }

                cumulativeA.Add(RunningTotal(a, 0));
                cumulativeB.Add(RunningTotal(b, carriedIn));
            }

            double[] Over(List<double[]> series, Func<IEnumerable<double>, double> aggregate) =>
                Enumerable.Range(0, dayCount).Select(i => aggregate(series.Select(x => x[i]))).ToArray();

            return new ForecastChart
            {
                Days = Enumerable.Range(1, dayCount).Select(x => period.Start.AddDays(x)).ToArray(),
                ActualDays = Math.Clamp((int)(period.DataTo.Date - period.Start).TotalDays, 0, dayCount),
                MeanA = Over(cumulativeA, x => x.Average()),
                MinA = Over(cumulativeA, x => x.Min()),
                MaxA = Over(cumulativeA, x => x.Max()),
                MeanB = Over(cumulativeB, x => x.Average()),
                MinB = Over(cumulativeB, x => x.Min()),
                MaxB = Over(cumulativeB, x => x.Max()),
                CarriedIn = carriedIn,
                InMoney = netBilling
            };
        }

        private static double[] RunningTotal(double[] daily, double start)
        {
            var result = new double[daily.Length];
            var sum = start;
            for (var i = 0; i < daily.Length; i++)
            {
                sum += daily[i];
                result[i] = sum;
            }

            return result;
        }
    }
}
