using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Model.Analysis
{
    public enum ProfileDays
    {
        All,

        /// <summary>
        /// Monday to Friday without public holidays.
        /// </summary>
        Workdays,

        /// <summary>
        /// Saturdays, Sundays and public holidays.
        /// </summary>
        FreeDays
    }

    /// <summary>
    /// Average energy of one hour of the day.
    /// </summary>
    /// <param name="Hour">Hour of the day, 0-23.</param>
    /// <param name="Days">Number of days with data in this hour.</param>
    public record ProfileHour(int Hour, double AverageTaken, double AverageFed, int Days)
    {
        public double AverageBalance => AverageFed - AverageTaken;
    }

    public static class DailyProfile
    {
        /// <summary>
        /// Average of each hour of the day over the days of the map. Days without data in an hour are not counted.
        /// </summary>
        public static List<ProfileHour> Build(HourDayMap map, ProfileDays days)
        {
            var columns = Enumerable.Range(0, map.Days.Length).Where(x => Includes(map.Days[x], days)).ToArray();

            return Enumerable.Range(0, HourDayMap.HoursInDay)
                .Select(hour =>
                {
                    var withData = columns.Where(x => !double.IsNaN(map.Taken[hour, x])).ToArray();
                    return withData.Length == 0
                        ? new ProfileHour(hour, double.NaN, double.NaN, 0)
                        : new ProfileHour(hour, withData.Average(x => map.Taken[hour, x]), withData.Average(x => map.Fed[hour, x]), withData.Length);
                })
                .ToList();
        }

        public static bool Includes(DateTime day, ProfileDays days)
        {
            var isFree = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || PolishHolidays.IsPublicHoliday(day);
            return days switch
            {
                ProfileDays.Workdays => !isFree,
                ProfileDays.FreeDays => isFree,
                _ => true
            };
        }
    }
}
