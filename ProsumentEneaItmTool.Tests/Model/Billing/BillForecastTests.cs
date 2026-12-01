using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Tests.Model.Billing
{
    internal class BillForecastTests
    {
        /// <summary>
        /// One record per hour in [from, to), Enea style (hour 12:00-13:00 marked 12:59).
        /// </summary>
        private static IEnumerable<ImportFileRecord> Hours(DateTime from, DateTime to, double taken, double fed = 0)
        {
            for (var hour = from; hour < to; hour = hour.AddHours(1))
            {
                yield return new ImportFileRecord
                {
                    Date = hour.AddMinutes(59),
                    TakenVolumeAfterBanancing = taken,
                    FedVolumeAfterBanancing = fed
                };
            }
        }

        private static BillingInput Input(IEnumerable<ImportFileRecord> records) => new()
        {
            Records = records.ToList(),
            Settings = new BillingSettings { PeriodMonths = 12, SettlementReading = new DateTime(2025, 1, 1) },
            NetMeteringCoefficient = 0.8,
            Prices = [new TariffPrices { ValidFrom = new DateTime(2024, 1, 1), EnergyHigh = 1, VatPercent = 0 }]
        };

        [Test]
        public void Forecast_FillsTheRestOfThePeriodWithTheSameHoursOfThePreviousYear()
        {
            var input = Input(Hours(new DateTime(2024, 1, 1), new DateTime(2025, 1, 1), taken: 1)
                .Concat(Hours(new DateTime(2025, 1, 1), new DateTime(2025, 7, 1), taken: 2)));

            var forecast = BillForecaster.Forecast(input, BillingCalculator.Calculate(input))!;

            // January-June 2025: 4344 hours x 2 kWh; July-December like 2024: 4416 hours x 1 kWh; 1 zł/kWh.
            Assert.Multiple(() =>
            {
                Assert.That(forecast.IsApproximate, Is.False);
                Assert.That(forecast.Scenarios, Has.Count.EqualTo(1), "2023 has no data");
                Assert.That(forecast.Scenarios[0].Label, Does.Contain("01.07.2024"));
                Assert.That(forecast.Scenarios[0].Period.IsComplete, Is.True);
                Assert.That(forecast.Actual.ConsumedKwh, Is.EqualTo(4344 * 2).Within(1e-6));
                Assert.That(forecast.MeanGross, Is.EqualTo(4344 * 2 + 4416).Within(1e-6));
                Assert.That(forecast.MinGross, Is.EqualTo(forecast.MaxGross));
            });
        }

        [Test]
        public void Forecast_EachPastYearIsAScenario()
        {
            var input = Input(Hours(new DateTime(2023, 1, 1), new DateTime(2024, 1, 1), taken: 3)
                .Concat(Hours(new DateTime(2024, 1, 1), new DateTime(2025, 1, 1), taken: 1))
                .Concat(Hours(new DateTime(2025, 1, 1), new DateTime(2025, 7, 1), taken: 2)));

            var forecast = BillForecaster.Forecast(input, BillingCalculator.Calculate(input))!;

            Assert.Multiple(() =>
            {
                Assert.That(forecast.Scenarios, Has.Count.EqualTo(2));
                Assert.That(forecast.MinGross, Is.EqualTo(4344 * 2 + 4416 * 1).Within(1e-6));
                Assert.That(forecast.MaxGross, Is.EqualTo(4344 * 2 + 4416 * 3).Within(1e-6));
            });
        }

        [Test]
        public void Forecast_WithoutPastYearsUsesTheAverageProfile()
        {
            var input = Input(Hours(new DateTime(2025, 6, 1), new DateTime(2025, 7, 1), taken: 1));

            var forecast = BillForecaster.Forecast(input, BillingCalculator.Calculate(input))!;

            Assert.Multiple(() =>
            {
                Assert.That(forecast.IsApproximate, Is.True);
                Assert.That(forecast.Scenarios, Has.Count.EqualTo(1));
                Assert.That(forecast.Scenarios[0].Period.ConsumedKwh, Is.EqualTo(720 + 4416).Within(1e-6));
            });
        }

        [Test]
        public void Forecast_NullWhenTheDataEndsAtAReading()
        {
            var input = Input(Hours(new DateTime(2024, 1, 1), new DateTime(2025, 1, 1), taken: 1));

            Assert.That(BillForecaster.Forecast(input, BillingCalculator.Calculate(input)), Is.Null);
        }

        [Test]
        public void Chart_RunningTotalsOfTakenAndOffsetEnergy()
        {
            var input = Input(Hours(new DateTime(2024, 1, 1), new DateTime(2025, 1, 1), taken: 1, fed: 0.5)
                .Concat(Hours(new DateTime(2025, 1, 1), new DateTime(2025, 7, 1), taken: 2)));
            var actual = BillingCalculator.Calculate(input);
            var forecast = BillForecaster.Forecast(input, actual)!;

            var chart = ForecastChart.Build(input, actual, forecast);

            Assert.Multiple(() =>
            {
                Assert.That(chart.Days, Has.Length.EqualTo(365));
                Assert.That(chart.ActualDays, Is.EqualTo(181));
                Assert.That(chart.MeanA[180], Is.EqualTo(4344 * 2).Within(1e-6));
                Assert.That(chart.MeanA[^1], Is.EqualTo(4344 * 2 + 4416).Within(1e-6));
                // 2024: 8784 h x 0.5 kWh x 0.8 = 3513.6 kWh surplus, all used in 2024, nothing carried in.
                Assert.That(chart.CarriedIn, Is.Zero);
                Assert.That(chart.MeanB[^1], Is.EqualTo(4416 * 0.5 * 0.8).Within(1e-6));
            });
        }
    }
}
