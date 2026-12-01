using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Shifting;

namespace ProsumentEneaItmTool.Tests.Model.Shifting
{
    internal class LoadShifterTests
    {
        private static ImportFileRecord Hour(int day, int hour, double taken = 0, double fed = 0) => new()
        {
            Date = new DateTime(2025, 6, day, hour, 59, 0),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken,
            FedVolumeBeforeBanancing = fed
        };

        [TestCase(18, 17, 22, true)]
        [TestCase(22, 17, 22, false)]
        [TestCase(23, 22, 6, true)]
        [TestCase(5, 22, 6, true)]
        [TestCase(6, 22, 6, false)]
        [TestCase(12, 0, 0, true)]
        public void IsWithin_HoursAlsoOverMidnight(int hour, int start, int end, bool expected)
        {
            Assert.That(LoadShifter.IsWithin(hour, start, end), Is.EqualTo(expected));
        }

        [Test]
        public void Shift_ToSurplus_UsesOnlyTheSurplusAndThePower()
        {
            // Evening 4 kWh taken; noon 3 kWh and 1 kWh surplus; device of 2 kW.
            var records = new[] { Hour(1, 12, fed: 3), Hour(1, 13, fed: 1), Hour(1, 19, taken: 4) };

            var run = LoadShifter.Shift(records, new ShiftSettings(DailyKwh: 5, PowerKw: 2, FromStart: 17, FromEnd: 22, ShiftTarget.Surplus, 0, 0));

            Assert.Multiple(() =>
            {
                // 2 kWh at 12:00 (power), 1 kWh at 13:00 (surplus); 1 kWh stays in the evening.
                Assert.That(run.Records[0].FedVolumeAfterBanancing, Is.EqualTo(1).Within(1e-9));
                Assert.That(run.Records[1].FedVolumeAfterBanancing, Is.Zero.Within(1e-9));
                Assert.That(run.Records[2].TakenVolumeAfterBanancing, Is.EqualTo(1).Within(1e-9));
                Assert.That(run.MovedKwh, Is.EqualTo(3).Within(1e-9));
                Assert.That(run.OnSurplusKwh, Is.EqualTo(3).Within(1e-9));
                Assert.That(records[2].TakenVolumeAfterBanancing, Is.EqualTo(4), "the input is not changed");
            });
        }

        [Test]
        public void Shift_ToWindow_SpreadsTheLoadAndUsesSurplusThere()
        {
            // 2 kWh moved from the evening to 11-13: 1 kWh an hour, 11:00 has 0.4 kWh surplus.
            var records = new[] { Hour(1, 11, fed: 0.4), Hour(1, 12), Hour(1, 20, taken: 3) };

            var run = LoadShifter.Shift(records, new ShiftSettings(2, 5, 17, 22, ShiftTarget.Window, 11, 13));

            Assert.Multiple(() =>
            {
                Assert.That(run.Records[0].FedVolumeAfterBanancing, Is.Zero.Within(1e-9));
                Assert.That(run.Records[0].TakenVolumeAfterBanancing, Is.EqualTo(0.6).Within(1e-9));
                Assert.That(run.Records[1].TakenVolumeAfterBanancing, Is.EqualTo(1).Within(1e-9));
                Assert.That(run.Records[2].TakenVolumeAfterBanancing, Is.EqualTo(1).Within(1e-9));
                Assert.That(run.MovedKwh, Is.EqualTo(2).Within(1e-9));
                Assert.That(run.OnSurplusKwh, Is.EqualTo(0.4).Within(1e-9));
            });
        }

        [Test]
        public void Shift_NeverMovesMoreThanWasTaken()
        {
            var records = new[] { Hour(1, 12, fed: 10), Hour(1, 18, taken: 1), Hour(1, 21, taken: 0.5) };

            var run = LoadShifter.Shift(records, new ShiftSettings(5, 10, 17, 22, ShiftTarget.Surplus, 0, 0));

            Assert.Multiple(() =>
            {
                Assert.That(run.MovedKwh, Is.EqualTo(1.5).Within(1e-9));
                Assert.That(run.Records[1].TakenVolumeAfterBanancing, Is.Zero.Within(1e-9));
                Assert.That(run.Records[2].TakenVolumeAfterBanancing, Is.Zero.Within(1e-9));
                Assert.That(run.Records[0].FedVolumeAfterBanancing, Is.EqualTo(8.5).Within(1e-9));
            });
        }

        [Test]
        public void Compare_SavingsAndAverageDay()
        {
            // Every June day: 4 kWh surplus at noon, 2 kWh taken at 19:00; moved to the surplus.
            var records = Enumerable.Range(1, 30)
                .SelectMany(day => new[] { Hour(day, 12, fed: 4), Hour(day, 19, taken: 2) })
                .ToList();

            BillingInput InputFor(IReadOnlyList<ImportFileRecord> x) => new()
            {
                Records = x,
                Settings = new BillingSettings { PeriodMonths = 1, SettlementReading = new DateTime(2025, 1, 1) },
                NetMeteringCoefficient = 0.8,
                Prices = [new TariffPrices { ValidFrom = new DateTime(2025, 1, 1), EnergyHigh = 1, VatPercent = 0 }]
            };

            var comparison = ShiftCalculator.Compare(records, InputFor, new ShiftSettings(2, 3, 17, 22, ShiftTarget.Surplus, 0, 0))!;

            Assert.Multiple(() =>
            {
                // Before: 3.2 kWh of opust covers 2 kWh a day, nothing to pay; after: still nothing, so no savings in net-metering.
                Assert.That(comparison.Run.MovedKwh, Is.EqualTo(60).Within(1e-9));
                Assert.That(comparison.YearlySavings, Is.Zero.Within(1e-9));
                Assert.That(comparison.TakenByHourBefore[19], Is.EqualTo(2).Within(1e-9));
                Assert.That(comparison.TakenByHourAfter[19], Is.Zero.Within(1e-9));
                Assert.That(comparison.FedByHourAfter[12], Is.EqualTo(2).Within(1e-9));
            });
        }
    }
}
