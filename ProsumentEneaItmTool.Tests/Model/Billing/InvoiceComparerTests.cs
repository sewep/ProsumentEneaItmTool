using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Tests.Model.Billing
{
    internal class InvoiceComparerTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken + 1,
            FedVolumeBeforeBanancing = fed + 1
        };

        /// <summary>
        /// Every hour of the given days with the same values.
        /// </summary>
        private static List<ImportFileRecord> Hours(DateTime from, DateTime end, double taken, double fed)
        {
            var records = new List<ImportFileRecord>();
            for (var hour = from; hour < end; hour = hour.AddHours(1))
            {
                records.Add(Hour(hour, taken, fed));
            }

            return records;
        }

        private static Func<DateTime, int, BillingInput> InputFor(IReadOnlyList<ImportFileRecord> records) => (reading, months) => new BillingInput
        {
            Records = records,
            Settings = new BillingSettings { PeriodMonths = months, SettlementReading = reading },
            NetMeteringCoefficient = 0.8,
            Prices = [new TariffPrices { ValidFrom = new DateTime(2020, 1, 1), EnergyHigh = 1, EnergyLow = 1, VatPercent = 0 }]
        };

        [Test]
        public void Compare_SumsTheDataOfTheInvoicedDays()
        {
            var records = Hours(new DateTime(2025, 1, 1), new DateTime(2025, 1, 4), taken: 1, fed: 0.5);
            var invoice = new Invoice { From = new DateTime(2025, 1, 2), To = new DateTime(2025, 1, 2), ConsumedKwh = 25 };

            var comparison = InvoiceComparer.Compare(invoice, records, InputFor(records));

            Assert.Multiple(() =>
            {
                Assert.That(comparison.DataConsumedKwh, Is.EqualTo(24).Within(1e-9));
                Assert.That(comparison.DataFedKwh, Is.EqualTo(12).Within(1e-9));
                Assert.That(comparison.Coverage, Is.EqualTo(1));
                Assert.That(comparison.HasAllData, Is.True);
                // One day is not whole months, the bill is not calculated.
                Assert.That(comparison.Calculated, Is.Null);
            });
        }

        [Test]
        public void Compare_PartOfThePeriodWithoutData()
        {
            var records = Hours(new DateTime(2025, 1, 1), new DateTime(2025, 1, 16), taken: 1, fed: 0);
            var invoice = new Invoice { From = new DateTime(2025, 1, 1), To = new DateTime(2025, 1, 30) };

            var comparison = InvoiceComparer.Compare(invoice, records, InputFor(records));

            Assert.Multiple(() =>
            {
                Assert.That(comparison.Coverage, Is.EqualTo(0.5).Within(1e-9));
                Assert.That(comparison.HasAllData, Is.False);
            });
        }

        [Test]
        public void Compare_CalculatesTheBillForWholeMonths()
        {
            // Two months of data, the invoice covers February; the reading of the settings would be elsewhere.
            var records = Hours(new DateTime(2025, 1, 1), new DateTime(2025, 3, 1), taken: 1, fed: 0);
            var invoice = new Invoice { From = new DateTime(2025, 2, 1), To = new DateTime(2025, 2, 28) };

            var comparison = InvoiceComparer.Compare(invoice, records, InputFor(records));

            Assert.Multiple(() =>
            {
                Assert.That(comparison.Calculated, Is.Not.Null);
                Assert.That(comparison.Calculated!.Start, Is.EqualTo(new DateTime(2025, 2, 1)));
                Assert.That(comparison.Calculated.ToPayKwh, Is.EqualTo(28 * 24).Within(1e-6));
                Assert.That(comparison.Calculated.Gross, Is.EqualTo(28 * 24).Within(1e-6));
            });
        }

        [Test]
        public void Compare_NoDataInThePeriod()
        {
            var records = Hours(new DateTime(2025, 1, 1), new DateTime(2025, 1, 2), taken: 1, fed: 0);
            var invoice = new Invoice { From = new DateTime(2025, 6, 1), To = new DateTime(2025, 6, 30) };

            var comparison = InvoiceComparer.Compare(invoice, records, InputFor(records));

            Assert.Multiple(() =>
            {
                Assert.That(comparison.Coverage, Is.Zero);
                Assert.That(comparison.Calculated, Is.Null);
            });
        }

        [TestCase("2025-01-01", "2025-02-01", 1)]
        [TestCase("2025-01-15", "2025-03-15", 2)]
        [TestCase("2025-01-01", "2026-01-01", 12)]
        [TestCase("2025-01-01", "2025-01-31", null)]
        [TestCase("2025-01-01", "2027-01-01", null)]
        public void WholeMonths_OnlyForPeriodsOfWholeMonths(DateTime from, DateTime end, int? months)
        {
            Assert.That(InvoiceComparer.WholeMonths(from, end), Is.EqualTo(months));
        }
    }
}
