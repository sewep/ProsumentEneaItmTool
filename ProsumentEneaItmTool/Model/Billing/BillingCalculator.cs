using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.Billing
{
    /// <summary>
    /// One settlement period: energy, how it was offset and the amount to pay. Amounts in zł.
    /// </summary>
    public class BillPeriod
    {
        public DateTime Start { get; init; }

        /// <summary>
        /// Day of the settlement reading closing the period (exclusive end).
        /// </summary>
        public DateTime End { get; init; }

        /// <summary>
        /// False while the period is in progress: the values cover the data imported so far.
        /// </summary>
        public bool IsComplete { get; init; }

        /// <summary>
        /// Start of the imported data inside the period; later than <see cref="Start"/> in the first period.
        /// </summary>
        public DateTime DataFrom { get; init; }

        /// <summary>
        /// End of the imported data inside the period (exclusive).
        /// </summary>
        public DateTime DataTo { get; init; }

        public double ConsumedKwh => ConsumedByZone[0] + ConsumedByZone[1];

        /// <summary>
        /// Energy taken from the grid after hourly balancing, by <see cref="TariffZone"/>.
        /// </summary>
        public double[] ConsumedByZone { get; } = new double[2];

        public double FedKwh { get; set; }

        // Net-metering

        /// <summary>
        /// Fed energy of the period times the coefficient, kWh.
        /// </summary>
        public double CreditKwh { get; set; }

        public double CoveredFromPeriodKwh { get; set; }

        public double CoveredFromEarlierKwh { get; set; }

        /// <summary>
        /// Surplus fed more than 365 days before the reading, which cannot be offset any more, kWh.
        /// For a period in progress: what is lost at its reading, unless used before.
        /// </summary>
        public double ExpiredKwh { get; set; }

        /// <summary>
        /// Surplus left for the next periods, kWh.
        /// </summary>
        public double SurplusAfterKwh { get; set; }

        public double ToPayKwh => ToPayByZone[0] + ToPayByZone[1];

        /// <summary>
        /// Taken energy not offset, which is paid, by <see cref="TariffZone"/>. In net-billing all taken energy.
        /// </summary>
        public double[] ToPayByZone { get; } = new double[2];

        // Net-billing

        public double DepositAdded { get; set; }

        public double DepositUsed { get; set; }

        /// <summary>
        /// Deposit older than 12 months at the reading (for a period in progress: lost at its reading).
        /// </summary>
        public double DepositExpired { get; set; }

        public double DepositAfter { get; set; }

        // Amounts, net

        /// <summary>
        /// Energy sold by the seller, before the deposit.
        /// </summary>
        public double EnergyCost { get; set; }

        public double NetworkVariableCost { get; set; }

        /// <summary>
        /// Quality rate, RES and cogeneration fees.
        /// </summary>
        public double OtherVariableCost { get; set; }

        public double FixedCost { get; set; }

        public double Net => EnergyCost - DepositUsed + NetworkVariableCost + OtherVariableCost + FixedCost;

        public double Vat { get; set; }

        public double Gross => Net + Vat;
    }

    public class BillingResult
    {
        public List<BillPeriod> Periods { get; init; } = [];

        /// <summary>
        /// Imported data starts before the first price set; those hours are priced by the first set.
        /// </summary>
        public bool DataBeforeFirstPrices { get; init; }

        /// <summary>
        /// Hours with consumption priced with zero energy price, e.g. the price is not entered yet.
        /// </summary>
        public bool HasZeroEnergyPrice { get; init; }
    }

    public class BillingInput
    {
        /// <summary>
        /// Hourly records ordered by date.
        /// </summary>
        public IReadOnlyList<ImportFileRecord> Records { get; init; } = [];

        public BillingSettings Settings { get; init; } = new();

        /// <summary>
        /// Net-metering coefficient (0,8 or 0,7).
        /// </summary>
        public double NetMeteringCoefficient { get; init; } = 0.8;

        public IReadOnlyList<TariffPrices> Prices { get; init; } = [];

        /// <summary>
        /// Net-billing: value of the energy fed on each day, which goes to the deposit, zł.
        /// </summary>
        public IReadOnlyDictionary<DateTime, double> DepositByDay { get; init; } = new Dictionary<DateTime, double>();

        /// <summary>
        /// Dynamic tariff: energy price of the hour starting at the given time, zł/kWh; null uses the price list.
        /// </summary>
        public Func<DateTime, double?>? EnergyPriceAt { get; init; }
    }

    /// <summary>
    /// Settles the imported energy in settlement periods and prices it with the tariff.
    /// </summary>
    public static class BillingCalculator
    {
        /// <summary>
        /// Net-metering: energy fed not earlier than 365 days before the settlement reading is offset (RES act, art. 4).
        /// </summary>
        public const int NetMeteringValidityDays = 365;

        /// <summary>
        /// Net-billing: the deposit can be used for 12 months.
        /// </summary>
        public const int DepositValidityMonths = 12;

        private sealed class Lot
        {
            public DateTime Day { get; init; }
            public TariffZone Zone { get; init; }
            public double Amount { get; set; }
            public bool IsOwn { get; set; }
        }

        private sealed class PeriodPrices
        {
            public readonly double[] Consumed = new double[2];
            public readonly double[] EnergyCost = new double[2];
            public readonly double[] NetworkCost = new double[2];
            public readonly double[] OtherCost = new double[2];

            public double Average(double[] cost, TariffZone zone) =>
                Consumed[(int)zone] > 0 ? cost[(int)zone] / Consumed[(int)zone] : 0;
        }

        public static BillingResult Calculate(BillingInput input)
        {
            var records = input.Records;
            if (records.Count == 0)
            {
                return new BillingResult();
            }

            var prices = input.Prices.OrderBy(x => x.ValidFrom).ToList();
            if (prices.Count == 0)
            {
                prices.Add(new TariffPrices { ValidFrom = DateTime.MinValue });
            }

            var settings = input.Settings;
            var zones = new TariffZones(settings.Tariff, settings.G12AfternoonStart, settings.G12NightStart);
            var dataStart = HourStart(records[0].Date);
            var dataEnd = HourStart(records[^1].Date).AddHours(1);

            var periods = new List<BillPeriod>();
            var lots = new List<Lot>();
            var hasZeroEnergyPrice = false;
            var recordIndex = 0;

            foreach (var (start, end) in SettlementPeriods(settings.SettlementReading, settings.PeriodMonths, dataStart, dataEnd))
            {
                var period = new BillPeriod
                {
                    Start = start,
                    End = end,
                    IsComplete = end <= dataEnd,
                    DataFrom = start >= dataStart ? start : dataStart,
                    DataTo = end <= dataEnd ? end : dataEnd
                };
                var periodPrices = new PeriodPrices();
                var credits = new SortedDictionary<(DateTime Day, TariffZone Zone), double>();

                for (; recordIndex < records.Count && HourStart(records[recordIndex].Date) < end; recordIndex++)
                {
                    var record = records[recordIndex];
                    var hour = HourStart(record.Date);
                    var zone = zones.ZoneOf(hour);
                    var z = (int)zone;
                    var price = PriceAt(prices, hour);

                    period.ConsumedByZone[z] += record.TakenVolumeAfterBanancing;
                    period.FedKwh += record.FedVolumeAfterBanancing;

                    // A dynamic tariff gives its own price for each hour; hours without it use the price list.
                    var hourlyPrice = input.EnergyPriceAt?.Invoke(hour);
                    var energyPrice = hourlyPrice ?? price.EnergyPrice(zone);

                    periodPrices.Consumed[z] += record.TakenVolumeAfterBanancing;
                    periodPrices.EnergyCost[z] += record.TakenVolumeAfterBanancing * energyPrice;
                    periodPrices.NetworkCost[z] += record.TakenVolumeAfterBanancing * price.NetworkPrice(zone);
                    // The quality rate is paid like the network rate, for the energy left to pay after the offset;
                    // the OZE and cogeneration fees for all energy taken, so they are added directly.
                    periodPrices.OtherCost[z] += record.TakenVolumeAfterBanancing * price.Quality;
                    period.OtherVariableCost += record.TakenVolumeAfterBanancing * price.OzeAndCogeneration;

                    if (record.TakenVolumeAfterBanancing > 0 && hourlyPrice is null && energyPrice <= 0)
                    {
                        hasZeroEnergyPrice = true;
                    }

                    if (settings.System == SettlementSystem.NetMetering && record.FedVolumeAfterBanancing > 0)
                    {
                        var key = (hour.Date, zone);
                        credits[key] = credits.GetValueOrDefault(key) + record.FedVolumeAfterBanancing * input.NetMeteringCoefficient;
                    }
                }

                if (settings.System == SettlementSystem.NetMetering)
                {
                    SettleNetMetering(period, lots, credits, settings, zones.HasTwoZones);
                }
                else
                {
                    Array.Copy(period.ConsumedByZone, period.ToPayByZone, 2);
                }

                foreach (var zone in new[] { TariffZone.High, TariffZone.Low })
                {
                    var z = (int)zone;
                    period.EnergyCost += period.ToPayByZone[z] * periodPrices.Average(periodPrices.EnergyCost, zone);
                    period.NetworkVariableCost += period.ToPayByZone[z] * periodPrices.Average(periodPrices.NetworkCost, zone);
                    period.OtherVariableCost += period.ToPayByZone[z] * periodPrices.Average(periodPrices.OtherCost, zone);
                }

                if (settings.System == SettlementSystem.NetBilling)
                {
                    SettleDeposit(period, lots, input.DepositByDay);
                }

                // Fixed fees only for the time covered by the data.
                period.FixedCost = FixedCost(prices, period.DataFrom, period.DataTo);
                period.Vat = period.Net * PriceAt(prices, start).VatPercent / 100;

                periods.Add(period);
            }

            return new BillingResult
            {
                Periods = periods,
                DataBeforeFirstPrices = dataStart < prices[0].ValidFrom,
                HasZeroEnergyPrice = hasZeroEnergyPrice
            };
        }

        /// <summary>
        /// Settlement periods covering the data: readings every <paramref name="months"/> months from the given reading.
        /// </summary>
        public static IEnumerable<(DateTime Start, DateTime End)> SettlementPeriods(DateTime reading, int months, DateTime dataStart, DateTime dataEnd)
        {
            months = Math.Max(1, months);
            reading = reading.Date;

            var k = 0;
            while (reading.AddMonths(k * months) > dataStart)
            {
                k--;
            }

            while (reading.AddMonths(k * months) < dataEnd)
            {
                yield return (reading.AddMonths(k * months), reading.AddMonths((k + 1) * months));
                k++;
            }
        }

        private static void SettleNetMetering(BillPeriod period, List<Lot> lots, SortedDictionary<(DateTime Day, TariffZone Zone), double> credits, BillingSettings settings, bool hasTwoZones)
        {
            foreach (var lot in lots)
            {
                lot.IsOwn = false;
            }

            foreach (var ((day, zone), amount) in credits)
            {
                lots.Add(new Lot { Day = day, Zone = zone, Amount = amount, IsOwn = true });
                period.CreditKwh += amount;
            }

            // Energy fed earlier than 365 days before the reading is not offset.
            var oldestValid = period.End.AddDays(-NetMeteringValidityDays);
            period.ExpiredKwh = lots.Where(x => x.Day < oldestValid).Sum(x => x.Amount);
            lots.RemoveAll(x => x.Day < oldestValid);

            var deficit = (double[])period.ConsumedByZone.Clone();

            if (hasTwoZones && settings.ZoneBalancing == ZoneBalancing.PerZone)
            {
                // Each zone by its own surplus, then the rest offsets the zone with the higher network rate first.
                foreach (var zone in new[] { TariffZone.High, TariffZone.Low })
                {
                    deficit[(int)zone] = Offset(period, lots.Where(x => x.Zone == zone), deficit[(int)zone]);
                }

                foreach (var zone in new[] { TariffZone.High, TariffZone.Low })
                {
                    deficit[(int)zone] = Offset(period, lots, deficit[(int)zone]);
                }

                Array.Copy(deficit, period.ToPayByZone, 2);
            }
            else
            {
                // Together: what is left to pay is split between the zones in proportion to the taken energy.
                var total = deficit[0] + deficit[1];
                var left = Offset(period, lots, total);
                for (var z = 0; z < 2; z++)
                {
                    period.ToPayByZone[z] = total > 0 ? left * deficit[z] / total : 0;
                }
            }

            lots.RemoveAll(x => x.Amount <= 1e-9);
            period.SurplusAfterKwh = lots.Sum(x => x.Amount);
        }

        /// <summary>
        /// Takes the oldest surplus first, returns what is not offset.
        /// </summary>
        private static double Offset(BillPeriod period, IEnumerable<Lot> lots, double deficit)
        {
            foreach (var lot in lots.OrderBy(x => x.Day))
            {
                if (deficit <= 0)
                {
                    break;
                }

                var used = Math.Min(lot.Amount, deficit);
                lot.Amount -= used;
                deficit -= used;

                if (lot.IsOwn)
                {
                    period.CoveredFromPeriodKwh += used;
                }
                else
                {
                    period.CoveredFromEarlierKwh += used;
                }
            }

            return deficit;
        }

        private static void SettleDeposit(BillPeriod period, List<Lot> lots, IReadOnlyDictionary<DateTime, double> depositByDay)
        {
            foreach (var (day, value) in depositByDay.Where(x => x.Key >= period.Start && x.Key < period.End).OrderBy(x => x.Key))
            {
                lots.Add(new Lot { Day = day, Amount = value });
                period.DepositAdded += value;
            }

            period.DepositExpired = lots.Where(x => x.Day.AddMonths(DepositValidityMonths) < period.End).Sum(x => x.Amount);
            lots.RemoveAll(x => x.Day.AddMonths(DepositValidityMonths) < period.End);

            // The deposit pays only for the energy, not for the distribution.
            var toCover = period.EnergyCost;
            foreach (var lot in lots.OrderBy(x => x.Day))
            {
                if (toCover <= 0)
                {
                    break;
                }

                var used = Math.Min(lot.Amount, toCover);
                lot.Amount -= used;
                toCover -= used;
                period.DepositUsed += used;
            }

            lots.RemoveAll(x => x.Amount <= 1e-9);
            period.DepositAfter = lots.Sum(x => x.Amount);
        }

        /// <summary>
        /// Monthly fees for the part of each calendar month inside the range.
        /// </summary>
        private static double FixedCost(List<TariffPrices> prices, DateTime from, DateTime to)
        {
            var cost = 0.0;
            var monthStart = new DateTime(from.Year, from.Month, 1);

            for (; monthStart < to; monthStart = monthStart.AddMonths(1))
            {
                var monthEnd = monthStart.AddMonths(1);
                var overlapStart = from > monthStart ? from : monthStart;
                var overlapEnd = to < monthEnd ? to : monthEnd;
                if (overlapEnd <= overlapStart)
                {
                    continue;
                }

                var share = (overlapEnd - overlapStart).TotalDays / (monthEnd - monthStart).TotalDays;
                cost += share * PriceAt(prices, overlapStart).FixedMonthly;
            }

            return cost;
        }

        /// <summary>
        /// Price set valid at the given time; the first one before it. The list is ordered by the start date.
        /// </summary>
        public static TariffPrices PriceAt(IReadOnlyList<TariffPrices> prices, DateTime time)
        {
            var result = prices[0];
            foreach (var price in prices)
            {
                if (price.ValidFrom > time)
                {
                    break;
                }

                result = price;
            }

            return result;
        }

        /// <summary>
        /// Enea marks the hour 12:00-13:00 as 12:59.
        /// </summary>
        public static DateTime HourStart(DateTime eneaTime) => new(eneaTime.Year, eneaTime.Month, eneaTime.Day, eneaTime.Hour, 0, 0);
    }
}
