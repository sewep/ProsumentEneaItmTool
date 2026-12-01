using System.ComponentModel.DataAnnotations;

namespace ProsumentEneaItmTool.Domain
{
    /// <summary>
    /// Values copied by the user from a settlement invoice, to be compared with the imported data.
    /// Every value is optional: the user enters what the invoice shows.
    /// </summary>
    public class Invoice
    {
        [Key]
        public int Id { get; set; }

        /// <summary>
        /// First day of the invoiced period.
        /// </summary>
        public DateTime From { get; set; }

        /// <summary>
        /// Last day of the invoiced period (inclusive, as written on the invoice).
        /// </summary>
        public DateTime To { get; set; }

        /// <summary>
        /// Energy taken from the grid, kWh.
        /// </summary>
        public double? ConsumedKwh { get; set; }

        /// <summary>
        /// Energy fed to the grid, kWh.
        /// </summary>
        public double? FedKwh { get; set; }

        /// <summary>
        /// Energy to pay for after the net-metering offset, kWh.
        /// </summary>
        public double? ToPayKwh { get; set; }

        /// <summary>
        /// Amount of the invoice with VAT, zł.
        /// </summary>
        public double? GrossAmount { get; set; }

        /// <summary>
        /// End of the period as an exclusive bound: the day after <see cref="To"/>.
        /// </summary>
        public DateTime End => To.Date.AddDays(1);
    }
}
