using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Report;
using ProsumentEneaItmTool.UI;

namespace ProsumentEneaItmTool.Tests.Model.Report
{
    internal class ReportDocumentTests
    {
        private static List<ImportFileRecord> Hours(DateTime from, int count) =>
            Enumerable.Range(0, count).Select(x => new ImportFileRecord
            {
                Date = from.AddHours(x).AddMinutes(59),
                TakenVolumeAfterBanancing = x % 24 < 8 ? 0.6 : 0.2,
                FedVolumeAfterBanancing = x % 24 is >= 10 and < 16 ? 1.5 : 0,
                TakenVolumeBeforeBanancing = 0.7,
                FedVolumeBeforeBanancing = 1.6
            }).ToList();

        private static ReportInput Input(IReadOnlyList<ImportFileRecord> records) => new(
            new DateTime(2024, 1, 1),
            new DateTime(2025, 3, 31),
            records,
            new CalculationEnergyResults { ConsumedAfterBalancing = 100, FedAfterBalancing = 80 },
            "Opusty (współczynnik 0,80), taryfa G11, okresy 12-miesięczne od odczytu 01.06.2024.",
            [new("PROGNOZA", "≈ 1 234 zł", "2 lata wstecz")],
            [new BillPeriod { Start = new DateTime(2024, 6, 1), End = new DateTime(2025, 6, 1), DataFrom = new DateTime(2024, 6, 1), DataTo = new DateTime(2025, 4, 1) }],
            true,
            [new InvoiceComparison
            {
                Invoice = new Invoice { From = new DateTime(2024, 1, 1), To = new DateTime(2024, 1, 31), ConsumedKwh = 300, GrossAmount = 250 },
                DataConsumedKwh = 310,
                Coverage = 1
            }],
            [new DataGap(DataGapKind.Zeros, new DateTime(2024, 2, 14, 9, 0, 0), new DateTime(2024, 2, 14, 15, 0, 0))]);

        [Test]
        public void Build_DrawsAllChartsForData()
        {
            var data = ReportBuilder.Build(Input(Hours(new DateTime(2024, 1, 1), 24 * 455)));

            Assert.Multiple(() =>
            {
                Assert.That(data.Months, Has.Count.EqualTo(15));
                Assert.That(data.MonthsChart, Is.Not.Null.And.Not.Empty);
                Assert.That(data.MapChart, Is.Not.Null.And.Not.Empty);
                Assert.That(data.ProfileChart, Is.Not.Null.And.Not.Empty);
                Assert.That(data.YearsChart, Is.Not.Null.And.Not.Empty);
                // PNG signature.
                Assert.That(data.MapChart!.Take(4), Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47 }));
                Assert.That(data.EnergyReadouts.Select(x => x.Label), Is.EqualTo(new[] { "WYSŁANA", "POBRANA", "RÓŻNICA", "PO OPUŚCIE" }));
            });
        }

        [Test]
        public void Build_NoDataHasNoCharts()
        {
            var data = ReportBuilder.Build(Input([]));

            Assert.Multiple(() =>
            {
                Assert.That(data.Months, Is.Empty);
                Assert.That(data.MonthsChart, Is.Null);
                Assert.That(data.MapChart, Is.Null);
                Assert.That(data.ProfileChart, Is.Null);
                Assert.That(data.YearsChart, Is.Null);
            });
        }

        [Test]
        public void Generate_WritesAPdfWithAndWithoutData()
        {
            foreach (var records in new[] { Hours(new DateTime(2024, 1, 1), 24 * 60), [] })
            {
                using var stream = new MemoryStream();

                ReportDocument.Generate(ReportBuilder.Build(Input(records)), stream);

                Assert.That(stream.ToArray().Take(4), Is.EqualTo("%PDF"u8.ToArray()));
            }
        }
    }
}
