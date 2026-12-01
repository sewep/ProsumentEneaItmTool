using System.ComponentModel.DataAnnotations;

namespace ProsumentEneaItmTool.Domain
{
    /// <summary>
    /// How the prosumer is settled with the seller.
    /// </summary>
    public enum SettlementSystem
    {
        /// <summary>
        /// System opustów: fed energy times the coefficient (0,8 / 0,7) offsets taken energy, valid 365 days.
        /// </summary>
        NetMetering,

        /// <summary>
        /// Fed energy is valued by market prices and goes to the prosumer deposit, valid 12 months.
        /// </summary>
        NetBilling
    }

    /// <summary>
    /// Household tariff groups of ENEA Operator.
    /// </summary>
    public enum TariffGroup
    {
        G11,
        G12,
        G12w,
        G12as
    }

    /// <summary>
    /// Time zone of a tariff. G11 has only the high zone.
    /// </summary>
    public enum TariffZone
    {
        /// <summary>
        /// Day zone (G12, G12as) or peak zone (G12w); the whole day in G11.
        /// </summary>
        High = 0,

        /// <summary>
        /// Night zone (G12, G12as) or off-peak zone (G12w).
        /// </summary>
        Low = 1
    }

    /// <summary>
    /// How net-metering offsets energy in a two-zone tariff.
    /// </summary>
    public enum ZoneBalancing
    {
        /// <summary>
        /// Fed and taken energy of the whole day together.
        /// </summary>
        Joint,

        /// <summary>
        /// First within each zone, the rest of the surplus offsets the other zone.
        /// </summary>
        PerZone
    }

    /// <summary>
    /// Market price used for the net-billing deposit.
    /// </summary>
    public enum DepositPrice
    {
        Rce,
        Rcem
    }

    /// <summary>
    /// Settlement settings of the user, a single row.
    /// </summary>
    public class BillingSettings
    {
        [Key]
        public int Id { get; set; } = 1;

        public SettlementSystem System { get; set; } = SettlementSystem.NetMetering;

        public TariffGroup Tariff { get; set; } = TariffGroup.G11;

        /// <summary>
        /// Length of the settlement period: 1, 2, 6 or 12 months.
        /// </summary>
        public int PeriodMonths { get; set; } = 12;

        /// <summary>
        /// Day of any settlement reading. The other readings are every <see cref="PeriodMonths"/> months from it.
        /// </summary>
        public DateTime SettlementReading { get; set; } = new(2025, 1, 1);

        public ZoneBalancing ZoneBalancing { get; set; } = ZoneBalancing.PerZone;

        public DepositPrice DepositPrice { get; set; } = DepositPrice.Rce;

        /// <summary>
        /// G12: start of the two afternoon hours of the night zone (13, 14 or 15), in winter time.
        /// </summary>
        public int G12AfternoonStart { get; set; } = 13;

        /// <summary>
        /// G12: start of the eight night hours of the night zone (22 or 23), in winter time.
        /// </summary>
        public int G12NightStart { get; set; } = 22;

        public BillingSettings Copy() => (BillingSettings)MemberwiseClone();
    }

    /// <summary>
    /// Prices from the invoice, valid from the given day until the next price set. All net (without VAT).
    /// </summary>
    public class TariffPrices
    {
        [Key]
        public int Id { get; set; }

        public DateTime ValidFrom { get; set; }

        /// <summary>
        /// Price of energy (seller), zł/kWh, day/peak zone or the whole day in G11.
        /// </summary>
        public double EnergyHigh { get; set; }

        /// <summary>
        /// Price of energy (seller), zł/kWh, night/off-peak zone.
        /// </summary>
        public double EnergyLow { get; set; }

        /// <summary>
        /// Variable component of the network rate, zł/kWh, day/peak zone or the whole day in G11.
        /// </summary>
        public double NetworkHigh { get; set; }

        /// <summary>
        /// Variable component of the network rate, zł/kWh, night/off-peak zone.
        /// </summary>
        public double NetworkLow { get; set; }

        /// <summary>
        /// Quality rate, zł/kWh.
        /// </summary>
        public double Quality { get; set; }

        /// <summary>
        /// RES (OZE) fee, zł/kWh.
        /// </summary>
        public double Oze { get; set; }

        /// <summary>
        /// Cogeneration fee, zł/kWh.
        /// </summary>
        public double Cogeneration { get; set; }

        /// <summary>
        /// Fixed component of the network rate, zł/month.
        /// </summary>
        public double NetworkFixed { get; set; }

        /// <summary>
        /// Transition fee, zł/month.
        /// </summary>
        public double Transition { get; set; }

        /// <summary>
        /// Subscription fee (distribution), zł/month.
        /// </summary>
        public double Subscription { get; set; }

        /// <summary>
        /// Capacity fee, zł/month.
        /// </summary>
        public double Capacity { get; set; }

        /// <summary>
        /// Trade fee (seller), zł/month.
        /// </summary>
        public double Trade { get; set; }

        public double VatPercent { get; set; } = 23;

        public double EnergyPrice(TariffZone zone) => zone == TariffZone.High ? EnergyHigh : EnergyLow;

        public double NetworkPrice(TariffZone zone) => zone == TariffZone.High ? NetworkHigh : NetworkLow;

        /// <summary>
        /// OZE and cogeneration fees, zł/kWh. Unlike the other variable rates they are charged on all energy taken
        /// after balancing, before the net-metering offset (as on the Enea invoices).
        /// </summary>
        public double OzeAndCogeneration => Oze + Cogeneration;

        public double FixedMonthly => NetworkFixed + Transition + Subscription + Capacity + Trade;

        public TariffPrices Copy() => (TariffPrices)MemberwiseClone();

        /// <summary>
        /// Starting prices: distribution of ENEA Operator from 1.01.2025 (G11, 3-phase, 12-month period,
        /// yearly use above 2800 kWh) and the maximum household energy price of 2025. To be checked with the invoice.
        /// </summary>
        public static TariffPrices Default2025() => new()
        {
            ValidFrom = new DateTime(2025, 1, 1),
            EnergyHigh = 0.50,
            EnergyLow = 0.50,
            NetworkHigh = 0.2456,
            NetworkLow = 0.2456,
            Quality = 0.0321,
            Oze = 0.0035,
            Cogeneration = 0.0030,
            NetworkFixed = 10.14,
            Transition = 0.33,
            Subscription = 0.32,
            Capacity = 16.01,
            Trade = 0,
            VatPercent = 23
        };
    }
}
