using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProsumentEneaItmTool.Migrations
{
    /// <inheritdoc />
    public partial class AddBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BillingSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    System = table.Column<int>(type: "INTEGER", nullable: false),
                    Tariff = table.Column<int>(type: "INTEGER", nullable: false),
                    PeriodMonths = table.Column<int>(type: "INTEGER", nullable: false),
                    SettlementReading = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ZoneBalancing = table.Column<int>(type: "INTEGER", nullable: false),
                    DepositPrice = table.Column<int>(type: "INTEGER", nullable: false),
                    G12AfternoonStart = table.Column<int>(type: "INTEGER", nullable: false),
                    G12NightStart = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TariffPrices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ValidFrom = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EnergyHigh = table.Column<double>(type: "REAL", nullable: false),
                    EnergyLow = table.Column<double>(type: "REAL", nullable: false),
                    NetworkHigh = table.Column<double>(type: "REAL", nullable: false),
                    NetworkLow = table.Column<double>(type: "REAL", nullable: false),
                    Quality = table.Column<double>(type: "REAL", nullable: false),
                    Oze = table.Column<double>(type: "REAL", nullable: false),
                    Cogeneration = table.Column<double>(type: "REAL", nullable: false),
                    NetworkFixed = table.Column<double>(type: "REAL", nullable: false),
                    Transition = table.Column<double>(type: "REAL", nullable: false),
                    Subscription = table.Column<double>(type: "REAL", nullable: false),
                    Capacity = table.Column<double>(type: "REAL", nullable: false),
                    Trade = table.Column<double>(type: "REAL", nullable: false),
                    VatPercent = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TariffPrices", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillingSettings");

            migrationBuilder.DropTable(
                name: "TariffPrices");
        }
    }
}
