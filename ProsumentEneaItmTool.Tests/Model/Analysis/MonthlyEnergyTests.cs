using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.Tests.Model.Analysis
{
    internal class MonthlyEnergyTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken + 1,
            FedVolumeBeforeBanancing = fed + 1
        };

        private static IEnumerable<ImportFileRecord> WholeMonth(int year, int month, double taken, double fed)
        {
            var start = new DateTime(year, month, 1);
            for (var hour = start; hour < start.AddMonths(1); hour = hour.AddHours(1))
            {
                yield return Hour(hour, taken, fed);
            }
        }

        [Test]
        public void Aggregate_SumsEachMonthInOrder()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 2, 3, 10, 0, 0), taken: 2),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0), fed: 4),
                Hour(new DateTime(2025, 1, 1, 0, 0, 0), taken: 1, fed: 0.5),
            };

            var months = MonthlyEnergy.Aggregate(records);

            Assert.Multiple(() =>
            {
                Assert.That(months.Select(x => x.Month), Is.EqualTo(new[] { new DateTime(2025, 1, 1), new DateTime(2025, 2, 1) }));
                Assert.That(months[0].TakenAfterBalancing, Is.EqualTo(1).Within(1e-9));
                Assert.That(months[0].FedAfterBalancing, Is.EqualTo(4.5).Within(1e-9));
                Assert.That(months[0].TakenBeforeBalancing, Is.EqualTo(3).Within(1e-9));
                Assert.That(months[0].FedBeforeBalancing, Is.EqualTo(6.5).Within(1e-9));
                Assert.That(months[0].Hours, Is.EqualTo(2));
                Assert.That(months[1].TakenAfterBalancing, Is.EqualTo(2).Within(1e-9));
            });
        }

        [Test]
        public void Aggregate_WholeMonthIsComplete()
        {
            var month = MonthlyEnergy.Aggregate(WholeMonth(2025, 2, 0.5, 0.25)).Single();

            Assert.Multiple(() =>
            {
                Assert.That(month.Hours, Is.EqualTo(28 * 24));
                Assert.That(month.IsComplete, Is.True);
                Assert.That(month.Coverage, Is.EqualTo(1));
                Assert.That(month.TakenAfterBalancing, Is.EqualTo(28 * 24 * 0.5).Within(1e-9));
            });
        }

        [Test]
        public void Aggregate_MonthWithOneHourMissingIsComplete()
        {
            // The change to summer time: the day has only 23 hours.
            var records = WholeMonth(2025, 3, 1, 0).Where(x => x.Date != new DateTime(2025, 3, 30, 2, 59, 0));

            var month = MonthlyEnergy.Aggregate(records).Single();

            Assert.That(month.IsComplete, Is.True);
        }

        [Test]
        public void Aggregate_PartOfMonthIsNotComplete()
        {
            var records = WholeMonth(2025, 4, 1, 0).Where(x => x.Date.Day > 15);

            var month = MonthlyEnergy.Aggregate(records).Single();

            Assert.Multiple(() =>
            {
                Assert.That(month.IsComplete, Is.False);
                Assert.That(month.Coverage, Is.EqualTo(0.5).Within(1e-9));
            });
        }

        [Test]
        public void Aggregate_RepeatedHourCountsOnce()
        {
            // The change to winter time: Enea gives the repeated hour twice.
            var hour = new DateTime(2025, 10, 26, 2, 0, 0);

            var month = MonthlyEnergy.Aggregate([Hour(hour, taken: 1), Hour(hour, taken: 2)]).Single();

            Assert.Multiple(() =>
            {
                Assert.That(month.Hours, Is.EqualTo(1));
                Assert.That(month.TakenAfterBalancing, Is.EqualTo(3).Within(1e-9));
            });
        }

        [Test]
        public void Aggregate_NoRecordsGivesNoMonths()
        {
            Assert.That(MonthlyEnergy.Aggregate([]), Is.Empty);
        }
    }
}
