namespace ProsumentEneaItmTool.Model.Analysis
{
    /// <summary>
    /// Months of one year, index 0 is January. A month without complete data is null.
    /// </summary>
    public record YearMonths(int Year, MonthEnergy?[] Months);

    public static class YearOverYear
    {
        public const int MonthsInYear = 12;

        /// <summary>
        /// Groups the months by year, in order. Only complete months are kept: a part of a month would look like
        /// a drop in the comparison. A year without any complete month is left out.
        /// </summary>
        public static List<YearMonths> Build(IEnumerable<MonthEnergy> months)
        {
            return months
                .Where(x => x.IsComplete)
                .GroupBy(x => x.Month.Year)
                .OrderBy(x => x.Key)
                .Select(year =>
                {
                    var byMonth = new MonthEnergy?[MonthsInYear];
                    foreach (var month in year)
                    {
                        byMonth[month.Month.Month - 1] = month;
                    }

                    return new YearMonths(year.Key, byMonth);
                })
                .ToList();
        }

        /// <summary>
        /// Indexes of months that follow each other without a gap, so a line is not drawn across a missing month.
        /// </summary>
        public static List<int[]> Runs(YearMonths year)
        {
            var runs = new List<int[]>();
            var current = new List<int>();
            for (var i = 0; i < MonthsInYear; i++)
            {
                if (year.Months[i] is not null)
                {
                    current.Add(i);
                    continue;
                }

                if (current.Count > 0)
                {
                    runs.Add([.. current]);
                    current.Clear();
                }
            }

            if (current.Count > 0)
            {
                runs.Add([.. current]);
            }

            return runs;
        }
    }
}
