using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.Tests.Model.Analysis
{
    internal class DailyProfileTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken,
            FedVolumeBeforeBanancing = fed
        };

        // 2025-06-02 is a Monday, 2025-06-07 a Saturday.
        private static readonly DateTime _monday = new(2025, 6, 2);
        private static readonly DateTime _saturday = new(2025, 6, 7);

        [Test]
        public void Build_AveragesEachHourOverTheDays()
        {
            var records = new[]
            {
                Hour(_monday.AddHours(12), taken: 1, fed: 4),
                Hour(_monday.AddDays(1).AddHours(12), taken: 3, fed: 2),
            };

            var profile = DailyProfile.Build(HourDayMap.Build(records, false), ProfileDays.All);

            Assert.Multiple(() =>
            {
                Assert.That(profile, Has.Count.EqualTo(24));
                Assert.That(profile[12].AverageTaken, Is.EqualTo(2).Within(1e-9));
                Assert.That(profile[12].AverageFed, Is.EqualTo(3).Within(1e-9));
                Assert.That(profile[12].AverageBalance, Is.EqualTo(1).Within(1e-9));
                Assert.That(profile[12].Days, Is.EqualTo(2));
            });
        }

        [Test]
        public void Build_HourWithoutDataIsEmpty()
        {
            var profile = DailyProfile.Build(HourDayMap.Build([Hour(_monday.AddHours(12), taken: 1)], false), ProfileDays.All);

            Assert.Multiple(() =>
            {
                Assert.That(profile[3].Days, Is.Zero);
                Assert.That(profile[3].AverageTaken, Is.NaN);
            });
        }

        [Test]
        public void Build_DaysWithoutDataInTheHourAreNotCounted()
        {
            var records = new[]
            {
                Hour(_monday.AddHours(12), taken: 2),
                Hour(_monday.AddDays(2).AddHours(12), taken: 4),
            };

            var profile = DailyProfile.Build(HourDayMap.Build(records, false), ProfileDays.All);

            Assert.That(profile[12].AverageTaken, Is.EqualTo(3).Within(1e-9));
        }

        [Test]
        public void Build_WorkdaysAndFreeDaysAreSeparated()
        {
            var records = new[]
            {
                Hour(_monday.AddHours(8), taken: 1),
                Hour(_saturday.AddHours(8), taken: 5),
            };
            var map = HourDayMap.Build(records, false);

            Assert.Multiple(() =>
            {
                Assert.That(DailyProfile.Build(map, ProfileDays.Workdays)[8].AverageTaken, Is.EqualTo(1).Within(1e-9));
                Assert.That(DailyProfile.Build(map, ProfileDays.FreeDays)[8].AverageTaken, Is.EqualTo(5).Within(1e-9));
            });
        }

        [Test]
        public void Includes_PublicHolidayIsAFreeDay()
        {
            // 2025-11-11, Independence Day, is a Tuesday.
            var holiday = new DateTime(2025, 11, 11);

            Assert.Multiple(() =>
            {
                Assert.That(DailyProfile.Includes(holiday, ProfileDays.FreeDays), Is.True);
                Assert.That(DailyProfile.Includes(holiday, ProfileDays.Workdays), Is.False);
            });
        }
    }
}
