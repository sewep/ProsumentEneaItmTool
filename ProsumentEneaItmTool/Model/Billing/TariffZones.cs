using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.Billing
{
    /// <summary>
    /// Assigns an hour to a time zone of an ENEA Operator household tariff (tariff extract, point 3.2).
    /// </summary>
    public class TariffZones
    {
        // Meter clocks stay in winter time all year (point 3.2.9), so in summer the zones start an hour later on the clock.
        private static readonly TimeZoneInfo _polishTime = TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time");

        private readonly TariffGroup _tariff;
        private readonly int _g12AfternoonStart;
        private readonly int _g12NightStart;

        public TariffZones(TariffGroup tariff, int g12AfternoonStart = 13, int g12NightStart = 22)
        {
            _tariff = tariff;
            _g12AfternoonStart = g12AfternoonStart;
            _g12NightStart = g12NightStart;
        }

        public bool HasTwoZones => _tariff != TariffGroup.G11;

        /// <summary>
        /// Zone of the hour starting at the given local time.
        /// </summary>
        public TariffZone ZoneOf(DateTime hourStart)
        {
            if (_tariff == TariffGroup.G11)
            {
                return TariffZone.High;
            }

            var winterTime = _polishTime.IsDaylightSavingTime(hourStart) ? hourStart.AddHours(-1) : hourStart;
            var hour = winterTime.Hour;

            var isLow = _tariff switch
            {
                // Night zone: 2 hours in the afternoon and 8 hours at night, the clock hours set by the operator.
                TariffGroup.G12 => IsWithin(hour, _g12AfternoonStart, 2) || IsWithin(hour, _g12NightStart, 8),
                // Peak zone: working days 6:00-21:00; weekends and public holidays are off-peak all day.
                TariffGroup.G12w => IsFreeDay(winterTime) || !IsWithin(hour, 6, 15),
                // Day zone 6:00-22:00.
                TariffGroup.G12as => !IsWithin(hour, 6, 16),
                _ => false
            };

            return isLow ? TariffZone.Low : TariffZone.High;
        }

        /// <summary>
        /// Zone of an Enea record, which marks the hour 12:00-13:00 as 12:59.
        /// </summary>
        public TariffZone ZoneOfRecord(DateTime eneaTime) =>
            ZoneOf(new DateTime(eneaTime.Year, eneaTime.Month, eneaTime.Day, eneaTime.Hour, 0, 0));

        private static bool IsFreeDay(DateTime date) =>
            date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || PolishHolidays.IsPublicHoliday(date);

        private static bool IsWithin(int hour, int start, int length) => (hour - start + 24) % 24 < length;
    }
}
