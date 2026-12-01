using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Tests.Model.Billing
{
    internal class TariffZonesTests
    {
        [Test]
        public void EasterSunday_KnownDates()
        {
            Assert.Multiple(() =>
            {
                Assert.That(PolishHolidays.EasterSunday(2024), Is.EqualTo(new DateTime(2024, 3, 31)));
                Assert.That(PolishHolidays.EasterSunday(2025), Is.EqualTo(new DateTime(2025, 4, 20)));
                Assert.That(PolishHolidays.EasterSunday(2026), Is.EqualTo(new DateTime(2026, 4, 5)));
            });
        }

        [Test]
        public void IsPublicHoliday_FixedAndMovableDays()
        {
            Assert.Multiple(() =>
            {
                Assert.That(PolishHolidays.IsPublicHoliday(new DateTime(2025, 11, 11)), Is.True);
                Assert.That(PolishHolidays.IsPublicHoliday(new DateTime(2025, 4, 21)), Is.True, "Easter Monday");
                Assert.That(PolishHolidays.IsPublicHoliday(new DateTime(2025, 6, 19)), Is.True, "Corpus Christi");
                Assert.That(PolishHolidays.IsPublicHoliday(new DateTime(2024, 12, 24)), Is.False, "Christmas Eve before 2025");
                Assert.That(PolishHolidays.IsPublicHoliday(new DateTime(2025, 12, 24)), Is.True, "Christmas Eve from 2025");
                Assert.That(PolishHolidays.IsPublicHoliday(new DateTime(2025, 11, 12)), Is.False);
            });
        }

        [Test]
        public void G11_IsAlwaysHighZone()
        {
            var zones = new TariffZones(TariffGroup.G11);

            Assert.That(zones.ZoneOf(new DateTime(2025, 1, 1, 23, 0, 0)), Is.EqualTo(TariffZone.High));
        }

        [TestCase(13, TariffZone.Low)]
        [TestCase(14, TariffZone.Low)]
        [TestCase(15, TariffZone.High)]
        [TestCase(21, TariffZone.High)]
        [TestCase(22, TariffZone.Low)]
        [TestCase(5, TariffZone.Low)]
        [TestCase(6, TariffZone.High)]
        public void G12_InWinter_ZonesByClockHours(int hour, TariffZone expected)
        {
            var zones = new TariffZones(TariffGroup.G12);

            Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, hour, 0, 0)), Is.EqualTo(expected));
        }

        [TestCase(13, TariffZone.High)]
        [TestCase(14, TariffZone.Low)]
        [TestCase(15, TariffZone.Low)]
        [TestCase(22, TariffZone.High)]
        [TestCase(23, TariffZone.Low)]
        [TestCase(6, TariffZone.Low)]
        [TestCase(7, TariffZone.High)]
        public void G12_InSummer_ZonesAreAnHourLaterOnTheClock(int hour, TariffZone expected)
        {
            // The meter keeps winter time, so in July the 13-15 zone is 14-16 on the clock.
            var zones = new TariffZones(TariffGroup.G12);

            Assert.That(zones.ZoneOf(new DateTime(2025, 7, 15, hour, 0, 0)), Is.EqualTo(expected));
        }

        [Test]
        public void G12_OtherOperatorHours()
        {
            var zones = new TariffZones(TariffGroup.G12, g12AfternoonStart: 15, g12NightStart: 23);

            Assert.Multiple(() =>
            {
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 13, 0, 0)), Is.EqualTo(TariffZone.High));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 16, 0, 0)), Is.EqualTo(TariffZone.Low));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 22, 0, 0)), Is.EqualTo(TariffZone.High));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 6, 0, 0)), Is.EqualTo(TariffZone.Low));
            });
        }

        [Test]
        public void G12w_WeekendsAndHolidaysAreOffPeak()
        {
            var zones = new TariffZones(TariffGroup.G12w);

            Assert.Multiple(() =>
            {
                // Tuesday 14.01.2025.
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 14, 10, 0, 0)), Is.EqualTo(TariffZone.High));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 14, 21, 0, 0)), Is.EqualTo(TariffZone.Low));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 14, 5, 0, 0)), Is.EqualTo(TariffZone.Low));
                // Saturday 18.01.2025.
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 18, 10, 0, 0)), Is.EqualTo(TariffZone.Low));
                // Tuesday 11.11.2025, public holiday.
                Assert.That(zones.ZoneOf(new DateTime(2025, 11, 11, 10, 0, 0)), Is.EqualTo(TariffZone.Low));
            });
        }

        [Test]
        public void G12as_NightFrom22To6()
        {
            var zones = new TariffZones(TariffGroup.G12as);

            Assert.Multiple(() =>
            {
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 21, 0, 0)), Is.EqualTo(TariffZone.High));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 22, 0, 0)), Is.EqualTo(TariffZone.Low));
                Assert.That(zones.ZoneOf(new DateTime(2025, 1, 15, 6, 0, 0)), Is.EqualTo(TariffZone.High));
            });
        }

        [Test]
        public void ZoneOfRecord_UsesTheStartOfTheEneaHour()
        {
            // Enea marks 13:00-14:00 as 13:59.
            var zones = new TariffZones(TariffGroup.G12);

            Assert.Multiple(() =>
            {
                Assert.That(zones.ZoneOfRecord(new DateTime(2025, 1, 15, 12, 59, 0)), Is.EqualTo(TariffZone.High));
                Assert.That(zones.ZoneOfRecord(new DateTime(2025, 1, 15, 13, 59, 0)), Is.EqualTo(TariffZone.Low));
            });
        }
    }
}
