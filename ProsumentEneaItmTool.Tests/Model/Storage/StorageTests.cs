using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Storage;

namespace ProsumentEneaItmTool.Tests.Model.Storage
{
    internal class StorageTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken,
            FedVolumeBeforeBanancing = fed
        };

        [Test]
        public void Simulate_ChargesFromSurplusAndCoversLaterTaking()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 6, 1, 12, 0, 0), fed: 5),
                Hour(new DateTime(2025, 6, 1, 20, 0, 0), taken: 3),
                Hour(new DateTime(2025, 6, 1, 21, 0, 0), taken: 3),
            };

            var run = BatterySimulator.Simulate(records, new BatterySettings(4, 10, 1));

            Assert.Multiple(() =>
            {
                Assert.That(run.Records[0].FedVolumeAfterBanancing, Is.EqualTo(1).Within(1e-9));
                Assert.That(run.Records[1].TakenVolumeAfterBanancing, Is.Zero);
                Assert.That(run.Records[2].TakenVolumeAfterBanancing, Is.EqualTo(2).Within(1e-9));
                Assert.That(run.ChargedKwh, Is.EqualTo(4).Within(1e-9));
                Assert.That(run.DischargedKwh, Is.EqualTo(4).Within(1e-9));
                Assert.That(run.Cycles, Is.EqualTo(1).Within(1e-9));
                // The original records are not changed.
                Assert.That(records[0].FedVolumeAfterBanancing, Is.EqualTo(5));
            });
        }

        [Test]
        public void Simulate_PowerLimitsChargingInAnHour()
        {
            var run = BatterySimulator.Simulate([Hour(new DateTime(2025, 6, 1, 12, 0, 0), fed: 5)], new BatterySettings(10, 2, 1));

            Assert.That(run.Records[0].FedVolumeAfterBanancing, Is.EqualTo(3).Within(1e-9));
        }

        [Test]
        public void Simulate_LossesOfTheRoundTrip()
        {
            // 81% round trip: 90% when charging, 90% when discharging.
            var records = new[]
            {
                Hour(new DateTime(2025, 6, 1, 12, 0, 0), fed: 10),
                Hour(new DateTime(2025, 6, 1, 20, 0, 0), taken: 10),
            };

            var run = BatterySimulator.Simulate(records, new BatterySettings(9, 10, 0.81));

            Assert.Multiple(() =>
            {
                // 10 kWh in fills the 9 kWh capacity, 8.1 kWh comes out.
                Assert.That(run.Records[0].FedVolumeAfterBanancing, Is.Zero.Within(1e-9));
                Assert.That(run.Records[1].TakenVolumeAfterBanancing, Is.EqualTo(1.9).Within(1e-9));
            });
        }

        [Test]
        public void Compare_SavingsPerYearAndSizes()
        {
            // January 2025, every day 5 kWh surplus at noon and 5 kWh taken in the evening.
            var records = new List<ImportFileRecord>();
            for (var day = new DateTime(2025, 1, 1); day < new DateTime(2025, 2, 1); day = day.AddDays(1))
            {
                records.Add(Hour(day.AddHours(12), fed: 5));
                records.Add(Hour(day.AddHours(20), taken: 5));
            }

            BillingInput InputFor(IReadOnlyList<ImportFileRecord> x) => new()
            {
                Records = x,
                Settings = new BillingSettings { PeriodMonths = 1, SettlementReading = new DateTime(2025, 1, 1) },
                NetMeteringCoefficient = 0.8,
                Prices = [new TariffPrices { ValidFrom = new DateTime(2025, 1, 1), EnergyHigh = 1, VatPercent = 0 }]
            };

            var comparison = StorageCalculator.Compare(records, InputFor, new BatterySettings(5, 5, 1), costPerKwh: 2000)!;

            // Without the battery 4 kWh of the 5 are offset each day, 1 kWh is paid; with it nothing is paid.
            // The data spans from the first hour (1.01 12:00) to the end of the last one (31.01 21:00).
            var years = (new DateTime(2025, 1, 31, 21, 0, 0) - new DateTime(2025, 1, 1, 12, 0, 0)).TotalDays / 365.25;
            Assert.Multiple(() =>
            {
                Assert.That(comparison.Baseline.Periods.Sum(x => x.Gross), Is.EqualTo(31).Within(1e-9));
                Assert.That(comparison.Selected.Bills.Periods.Sum(x => x.Gross), Is.Zero.Within(1e-9));
                Assert.That(comparison.Selected.YearlySavings, Is.EqualTo(31 / years).Within(1e-6));
                Assert.That(comparison.Selected.TakenLessPerYear, Is.EqualTo(155 / years).Within(1e-6));
                Assert.That(comparison.Selected.Cost, Is.EqualTo(10000));
                Assert.That(comparison.Selected.PaybackYears, Is.EqualTo(10000 / (31 / years)).Within(1e-6));
                Assert.That(comparison.Sizes.Select(x => x.Battery.CapacityKwh), Is.EqualTo(StorageCalculator.Capacities));
                Assert.That(comparison.TakenByMonth.Single().Without, Is.EqualTo(155).Within(1e-9));
                Assert.That(comparison.TakenByMonth.Single().With, Is.Zero.Within(1e-9));
            });
        }

        [Test]
        public void Compare_NoPaybackWhenNothingIsSaved()
        {
            var records = new[] { Hour(new DateTime(2025, 1, 1, 20, 0, 0), taken: 5) };

            BillingInput InputFor(IReadOnlyList<ImportFileRecord> x) => new()
            {
                Records = x,
                Prices = [new TariffPrices { ValidFrom = new DateTime(2025, 1, 1), EnergyHigh = 1 }]
            };

            var comparison = StorageCalculator.Compare(records, InputFor, new BatterySettings(5, 5, 0.9), costPerKwh: 2000)!;

            Assert.That(comparison.Selected.PaybackYears, Is.Null);
        }
    }
}
