namespace ProsumentEneaItmTool.Model.Billing
{
    /// <summary>
    /// Public holidays in Poland (dni ustawowo wolne od pracy), needed by the G12w off-peak zone.
    /// </summary>
    public static class PolishHolidays
    {
        /// <summary>
        /// Christmas Eve is a public holiday from 2025.
        /// </summary>
        private const int ChristmasEveFrom = 2025;

        public static bool IsPublicHoliday(DateTime date)
        {
            date = date.Date;

            var isFixed = (date.Month, date.Day) switch
            {
                (1, 1) or (1, 6) or (5, 1) or (5, 3) or (8, 15) or (11, 1) or (11, 11) or (12, 25) or (12, 26) => true,
                (12, 24) => date.Year >= ChristmasEveFrom,
                _ => false
            };

            if (isFixed)
            {
                return true;
            }

            var easter = EasterSunday(date.Year);

            // Easter Sunday and Monday, Pentecost Sunday, Corpus Christi.
            return date == easter || date == easter.AddDays(1) || date == easter.AddDays(49) || date == easter.AddDays(60);
        }

        /// <summary>
        /// Gregorian Easter Sunday (anonymous Gregorian algorithm).
        /// </summary>
        public static DateTime EasterSunday(int year)
        {
            var a = year % 19;
            var b = year / 100;
            var c = year % 100;
            var d = b / 4;
            var e = b % 4;
            var f = (b + 8) / 25;
            var g = (b - f + 1) / 3;
            var h = (19 * a + b - d - g + 15) % 30;
            var i = c / 4;
            var k = c % 4;
            var l = (32 + 2 * e + 2 * i - h - k) % 7;
            var m = (a + 11 * h + 22 * l) / 451;
            var month = (h + l - 7 * m + 114) / 31;
            var day = (h + l - 7 * m + 114) % 31 + 1;

            return new DateTime(year, month, day);
        }
    }
}
