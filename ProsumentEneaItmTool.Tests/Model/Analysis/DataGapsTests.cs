using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.Tests.Model.Analysis
{
    internal class DataGapsTests
    {
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0.5, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeBeforeBanancing = taken,
            FedVolumeBeforeBanancing = fed,
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed
        };

        private static List<ImportFileRecord> Hours(DateTime from, int count) =>
            Enumerable.Range(0, count).Select(x => Hour(from.AddHours(x))).ToList();

        private static readonly DateTime _day = new(2025, 6, 2);

        [Test]
        public void Find_CompleteDataHasNoGaps()
        {
            Assert.That(DataGaps.Find(Hours(_day, 72)), Is.Empty);
        }

        [Test]
        public void Find_MissingHoursAreOneGap()
        {
            var records = Hours(_day, 48).Where(x => x.Date.Day != 2 || x.Date.Hour is < 10 or > 13).ToList();

            var gap = DataGaps.Find(records).Single();

            Assert.Multiple(() =>
            {
                Assert.That(gap.Kind, Is.EqualTo(DataGapKind.Missing));
                Assert.That(gap.From, Is.EqualTo(_day.AddHours(10)));
                Assert.That(gap.To, Is.EqualTo(_day.AddHours(14)));
                Assert.That(gap.Hours, Is.EqualTo(4));
            });
        }

        [Test]
        public void Find_MissingWholeDays()
        {
            var records = Hours(_day, 24).Concat(Hours(_day.AddDays(3), 24)).ToList();

            var gap = DataGaps.Find(records).Single();

            Assert.Multiple(() =>
            {
                Assert.That(gap.From, Is.EqualTo(_day.AddDays(1)));
                Assert.That(gap.Hours, Is.EqualTo(48));
            });
        }

        [Test]
        public void Find_HourSkippedAtSummerTimeIsNotMissing()
        {
            // 2025-03-30: the clock goes from 2:00 to 3:00.
            var change = new DateTime(2025, 3, 30);
            var records = Hours(change.AddDays(-1), 72).Where(x => x.Date != change.AddHours(1).AddMinutes(59)).ToList();

            Assert.That(DataGaps.Find(records), Is.Empty);
        }

        [Test]
        public void Find_SecondHourMissingAtSummerTimeIsAGap()
        {
            var change = new DateTime(2025, 3, 30);
            var records = Hours(change, 24).Where(x => x.Date.Hour is not (1 or 2)).ToList();

            var gap = DataGaps.Find(records).Single();

            Assert.That(gap.Hours, Is.EqualTo(1));
        }

        [Test]
        public void Find_RepeatedHourInAutumnIsNotReported()
        {
            var records = Hours(new DateTime(2025, 10, 26), 24);
            records.Add(Hour(new DateTime(2025, 10, 26, 2, 0, 0)));

            Assert.That(DataGaps.Find(records), Is.Empty);
        }

        [Test]
        public void Find_RunOfZerosIsReported()
        {
            var records = Hours(_day, 24);
            for (var hour = 9; hour <= 14; hour++)
            {
                records[hour] = Hour(_day.AddHours(hour), taken: 0, fed: 0);
            }

            var gap = DataGaps.Find(records).Single();

            Assert.Multiple(() =>
            {
                Assert.That(gap.Kind, Is.EqualTo(DataGapKind.Zeros));
                Assert.That(gap.From, Is.EqualTo(_day.AddHours(9)));
                Assert.That(gap.To, Is.EqualTo(_day.AddHours(15)));
                Assert.That(gap.Hours, Is.EqualTo(6));
            });
        }

        [Test]
        public void Find_ShortRunOfZerosAndZeroWithFeedingAreNotReported()
        {
            var records = Hours(_day, 24);
            records[3] = Hour(_day.AddHours(3), taken: 0, fed: 0);
            records[4] = Hour(_day.AddHours(4), taken: 0, fed: 0);
            for (var hour = 10; hour <= 15; hour++)
            {
                // Nothing taken, but fed: the installation covers the house.
                records[hour] = Hour(_day.AddHours(hour), taken: 0, fed: 2);
            }

            Assert.That(DataGaps.Find(records), Is.Empty);
        }

        [Test]
        public void Find_GapsAreInOrderOfTime()
        {
            var records = Hours(_day, 48).Where(x => x.Date.Day != 3 || x.Date.Hour != 5).ToList();
            for (var hour = 2; hour <= 6; hour++)
            {
                records[hour] = Hour(_day.AddHours(hour), taken: 0, fed: 0);
            }

            var gaps = DataGaps.Find(records);

            Assert.That(gaps.Select(x => x.Kind), Is.EqualTo(new[] { DataGapKind.Zeros, DataGapKind.Missing }));
        }

        [Test]
        public void Find_NoRecordsGivesNoGaps()
        {
            Assert.That(DataGaps.Find([]), Is.Empty);
        }
    }
}
