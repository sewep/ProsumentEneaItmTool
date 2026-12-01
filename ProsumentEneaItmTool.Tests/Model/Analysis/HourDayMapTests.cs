using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.Tests.Model.Analysis
{
    internal class HourDayMapTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken + 1,
            FedVolumeBeforeBanancing = fed + 2
        };

        [Test]
        public void Build_PutsEachHourInItsRowAndDay()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 6, 1, 0, 0, 0), taken: 0.3),
                Hour(new DateTime(2025, 6, 2, 13, 0, 0), fed: 2.5),
            };

            var map = HourDayMap.Build(records, beforeBalancing: false);

            Assert.Multiple(() =>
            {
                Assert.That(map.Days, Is.EqualTo(new[] { new DateTime(2025, 6, 1), new DateTime(2025, 6, 2) }));
                Assert.That(map.Taken[0, 0], Is.EqualTo(0.3).Within(1e-9));
                Assert.That(map.Fed[0, 0], Is.Zero);
                Assert.That(map.Fed[13, 1], Is.EqualTo(2.5).Within(1e-9));
                Assert.That(map.Taken[13, 0], Is.NaN);
            });
        }

        [Test]
        public void Build_DaysWithoutDataAreEmptyColumns()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 6, 1, 10, 0, 0), taken: 1),
                Hour(new DateTime(2025, 6, 4, 10, 0, 0), taken: 1),
            };

            var map = HourDayMap.Build(records, beforeBalancing: false);

            Assert.Multiple(() =>
            {
                Assert.That(map.Days, Has.Length.EqualTo(4));
                Assert.That(Enumerable.Range(0, 24).Select(x => map.Taken[x, 1]), Is.All.NaN);
            });
        }

        [Test]
        public void Build_BeforeBalancingUsesTheOtherValues()
        {
            var map = HourDayMap.Build([Hour(new DateTime(2025, 6, 1, 12, 0, 0), taken: 1, fed: 3)], beforeBalancing: true);

            Assert.Multiple(() =>
            {
                Assert.That(map.Taken[12, 0], Is.EqualTo(2).Within(1e-9));
                Assert.That(map.Fed[12, 0], Is.EqualTo(5).Within(1e-9));
            });
        }

        [Test]
        public void Build_RepeatedHourIsSummed()
        {
            var hour = new DateTime(2025, 10, 26, 2, 0, 0);

            var map = HourDayMap.Build([Hour(hour, taken: 1), Hour(hour, taken: 2)], beforeBalancing: false);

            Assert.That(map.Taken[2, 0], Is.EqualTo(3).Within(1e-9));
        }

        [Test]
        public void Balance_IsFedMinusTaken()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 6, 1, 12, 0, 0), taken: 0.5, fed: 3),
                Hour(new DateTime(2025, 6, 1, 20, 0, 0), taken: 2),
            };

            var balance = HourDayMap.Build(records, beforeBalancing: false).Balance();

            Assert.Multiple(() =>
            {
                Assert.That(balance[12, 0], Is.EqualTo(2.5).Within(1e-9));
                Assert.That(balance[20, 0], Is.EqualTo(-2).Within(1e-9));
                Assert.That(balance[3, 0], Is.NaN);
            });
        }

        [Test]
        public void Build_NoRecordsGivesEmptyMap()
        {
            var map = HourDayMap.Build([], beforeBalancing: false);

            Assert.That(map.Days, Is.Empty);
        }
    }
}
