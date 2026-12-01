using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.Tests.Model.Analysis
{
    internal class YearOverYearTests
    {
        private static MonthEnergy Month(int year, int month, double taken = 1, bool complete = true)
        {
            var hours = DateTime.DaysInMonth(year, month) * 24;
            return new MonthEnergy(new DateTime(year, month, 1), taken, 0, taken, 0, complete ? hours : hours / 2);
        }

        [Test]
        public void Build_PutsMonthsOfEachYearInPlace()
        {
            var years = YearOverYear.Build([Month(2024, 11, 5), Month(2024, 12, 6), Month(2025, 1, 7)]);

            Assert.Multiple(() =>
            {
                Assert.That(years.Select(x => x.Year), Is.EqualTo(new[] { 2024, 2025 }));
                Assert.That(years[0].Months[10]!.TakenAfterBalancing, Is.EqualTo(5));
                Assert.That(years[0].Months[11]!.TakenAfterBalancing, Is.EqualTo(6));
                Assert.That(years[0].Months[0], Is.Null);
                Assert.That(years[1].Months[0]!.TakenAfterBalancing, Is.EqualTo(7));
            });
        }

        [Test]
        public void Build_SkipsIncompleteMonths()
        {
            var years = YearOverYear.Build([Month(2025, 1), Month(2025, 2, complete: false), Month(2026, 3, complete: false)]);

            Assert.Multiple(() =>
            {
                Assert.That(years.Select(x => x.Year), Is.EqualTo(new[] { 2025 }));
                Assert.That(years[0].Months[1], Is.Null);
            });
        }

        [Test]
        public void Runs_SplitAtMissingMonths()
        {
            var year = YearOverYear.Build([Month(2025, 1), Month(2025, 2), Month(2025, 5), Month(2025, 11), Month(2025, 12)]).Single();

            var runs = YearOverYear.Runs(year);

            Assert.That(runs, Is.EqualTo(new[] { new[] { 0, 1 }, new[] { 4 }, new[] { 10, 11 } }));
        }
    }
}
