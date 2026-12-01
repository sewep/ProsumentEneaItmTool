using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Comparison;

namespace ProsumentEneaItmTool.Tests.Model.Comparison
{
    internal class SystemComparerTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken,
            FedVolumeBeforeBanancing = fed
        };

        private static readonly DateTime Noon = new(2025, 6, 1, 12, 0, 0);
        private static readonly DateTime Evening = new(2025, 6, 1, 20, 0, 0);

        private static ComparisonInput Input(Dictionary<DateTime, double>? rce = null) => new()
        {
            // 10 kWh fed at noon, 10 kWh taken in the evening.
            Records = [Hour(Noon, fed: 10), Hour(Evening, taken: 10)],
            Settings = new BillingSettings { PeriodMonths = 12, SettlementReading = new DateTime(2025, 1, 1) },
            Prices = [new TariffPrices { ValidFrom = new DateTime(2025, 1, 1), EnergyHigh = 1, NetworkHigh = 0.2, VatPercent = 0 }],
            NetMeteringCoefficient = 0.8,
            DepositCoefficient = 1.23,
            RceByHour = rce ?? new Dictionary<DateTime, double> { [Noon] = 300, [Evening] = 600 },
            RcemByMonth = new Dictionary<DateTime, double> { [new DateTime(2025, 6, 1)] = 400 },
            DynamicMargin = 0.08
        };

        private static SystemResult Get(SystemComparison comparison, SettlementOption option) =>
            comparison.Systems.Single(x => x.Option == option);

        [Test]
        public void Compare_SettlesTheSameDataInEachSystem()
        {
            var comparison = SystemComparer.Compare(Input())!;

            Assert.Multiple(() =>
            {
                // Opusty: 8 kWh offset, 2 kWh paid with distribution.
                Assert.That(Get(comparison, SettlementOption.NetMetering).Gross, Is.EqualTo(2 * 1 + 2 * 0.2).Within(1e-9));
                Assert.That(Get(comparison, SettlementOption.NetMetering).IsCurrent, Is.True);

                // Net-billing RCE: deposit 10 kWh x 0,30 zł x 1,23 pays part of the energy.
                Assert.That(Get(comparison, SettlementOption.NetBillingRce).DepositUsed, Is.EqualTo(3.69).Within(1e-9));
                Assert.That(Get(comparison, SettlementOption.NetBillingRce).Gross, Is.EqualTo(10 - 3.69 + 2).Within(1e-9));

                // Net-billing RCEm: 10 kWh x 0,40 zł x 1,23.
                Assert.That(Get(comparison, SettlementOption.NetBillingRcem).Gross, Is.EqualTo(10 - 4.92 + 2).Within(1e-9));

                // Dynamic: evening energy at 0,60 + 0,08 zł/kWh, deposit by RCE.
                Assert.That(Get(comparison, SettlementOption.NetBillingDynamic).EnergyCost, Is.EqualTo(6.8).Within(1e-9));
                Assert.That(Get(comparison, SettlementOption.NetBillingDynamic).Gross, Is.EqualTo(6.8 - 3.69 + 2).Within(1e-9));

                Assert.That(comparison.Systems.All(x => x.MissingPriceShare == 0), Is.True);
            });
        }

        [Test]
        public void Compare_ReportsEnergyWithoutMarketPrices()
        {
            // No RCE for the noon hour: the deposit of that energy is missing.
            var comparison = SystemComparer.Compare(Input(new Dictionary<DateTime, double> { [Evening] = 600 }))!;

            Assert.Multiple(() =>
            {
                Assert.That(Get(comparison, SettlementOption.NetBillingRce).MissingPriceShare, Is.EqualTo(1));
                Assert.That(Get(comparison, SettlementOption.NetBillingRce).DepositUsed, Is.Zero);
                Assert.That(Get(comparison, SettlementOption.NetBillingRcem).MissingPriceShare, Is.Zero);
                Assert.That(Get(comparison, SettlementOption.NetBillingDynamic).MissingPriceShare, Is.EqualTo(1));
            });
        }

        [Test]
        public void Compare_LastYearUsesOnlyTheLast12Months()
        {
            var input = Input();
            var withOldData = new ComparisonInput
            {
                Records = [Hour(new DateTime(2023, 6, 1, 20, 0, 0), taken: 100), .. input.Records],
                Settings = input.Settings,
                Prices = input.Prices,
                RceByHour = input.RceByHour,
                RcemByMonth = input.RcemByMonth,
                Window = ComparisonWindow.LastYear
            };

            var comparison = SystemComparer.Compare(withOldData)!;

            Assert.Multiple(() =>
            {
                Assert.That(comparison.From, Is.EqualTo(Noon));
                Assert.That(Get(comparison, SettlementOption.NetMetering).Bills.Periods.Sum(x => x.ConsumedKwh), Is.EqualTo(10));
                Assert.That(SystemComparer.Compare(new ComparisonInput { Records = withOldData.Records, Prices = input.Prices, Window = ComparisonWindow.All })!.From,
                    Is.EqualTo(new DateTime(2023, 6, 1, 20, 0, 0)));
            });
        }
    }
}
