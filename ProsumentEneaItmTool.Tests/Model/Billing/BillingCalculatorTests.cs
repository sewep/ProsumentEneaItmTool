using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;

namespace ProsumentEneaItmTool.Tests.Model.Billing
{
    internal class BillingCalculatorTests
    {
        /// <summary>
        /// Record of the hour starting at the given time (Enea marks 12:00-13:00 as 12:59).
        /// </summary>
        private static ImportFileRecord Hour(DateTime hourStart, double taken = 0, double fed = 0) => new()
        {
            Date = hourStart.AddMinutes(59),
            TakenVolumeAfterBanancing = taken,
            FedVolumeAfterBanancing = fed,
            TakenVolumeBeforeBanancing = taken,
            FedVolumeBeforeBanancing = fed
        };

        private static TariffPrices Prices(DateTime from, double energy = 0.5, double energyLow = 0.5) => new()
        {
            ValidFrom = from,
            EnergyHigh = energy,
            EnergyLow = energyLow,
            VatPercent = 0
        };

        private static BillingSettings Settings(int months, DateTime reading, TariffGroup tariff = TariffGroup.G11,
            SettlementSystem system = SettlementSystem.NetMetering, ZoneBalancing balancing = ZoneBalancing.PerZone) => new()
        {
            System = system,
            Tariff = tariff,
            PeriodMonths = months,
            SettlementReading = reading,
            ZoneBalancing = balancing
        };

        [Test]
        public void SettlementPeriods_CoverTheDataFromTheReading()
        {
            var periods = BillingCalculator.SettlementPeriods(new DateTime(2025, 7, 1), 12, new DateTime(2024, 3, 15), new DateTime(2025, 9, 1)).ToList();

            Assert.That(periods, Is.EqualTo(new[]
            {
                (new DateTime(2023, 7, 1), new DateTime(2024, 7, 1)),
                (new DateTime(2024, 7, 1), new DateTime(2025, 7, 1)),
                (new DateTime(2025, 7, 1), new DateTime(2026, 7, 1)),
            }));
        }

        [Test]
        public void NetMetering_SurplusLaterInThePeriodOffsetsEarlierConsumption()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 10, 18, 0, 0), taken: 50),
                Hour(new DateTime(2025, 6, 10, 12, 0, 0), fed: 100),
                Hour(new DateTime(2025, 12, 31, 23, 0, 0)),
            };

            var result = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(12, new DateTime(2025, 1, 1)),
                NetMeteringCoefficient = 0.8,
                Prices = [Prices(new DateTime(2025, 1, 1))]
            });

            var period = result.Periods.Single();
            Assert.Multiple(() =>
            {
                Assert.That(period.IsComplete, Is.True);
                Assert.That(period.CreditKwh, Is.EqualTo(80).Within(1e-9));
                Assert.That(period.CoveredFromPeriodKwh, Is.EqualTo(50).Within(1e-9));
                Assert.That(period.ToPayKwh, Is.Zero);
                Assert.That(period.SurplusAfterKwh, Is.EqualTo(30).Within(1e-9));
                Assert.That(period.EnergyCost, Is.Zero);
            });
        }

        [Test]
        public void NetMetering_SurplusOlderThan365DaysAtTheReadingExpires()
        {
            var records = new[]
            {
                Hour(new DateTime(2024, 6, 10, 12, 0, 0), fed: 100),
                Hour(new DateTime(2025, 5, 20, 18, 0, 0), taken: 30),
                Hour(new DateTime(2025, 6, 20, 18, 0, 0), taken: 50),
            };

            var result = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1)),
                NetMeteringCoefficient = 0.8,
                Prices = [Prices(new DateTime(2024, 1, 1))]
            });

            var may = result.Periods.Single(x => x.Start == new DateTime(2025, 5, 1));
            var june = result.Periods.Single(x => x.Start == new DateTime(2025, 6, 1));
            Assert.Multiple(() =>
            {
                // Reading on 1.06.2025: energy from 10.06.2024 is still within 365 days.
                Assert.That(may.CoveredFromEarlierKwh, Is.EqualTo(30).Within(1e-9));
                Assert.That(may.ExpiredKwh, Is.Zero);
                Assert.That(may.SurplusAfterKwh, Is.EqualTo(50).Within(1e-9));

                // Reading on 1.07.2025: the rest is older than 365 days and is lost, June is paid.
                Assert.That(june.ExpiredKwh, Is.EqualTo(50).Within(1e-9));
                Assert.That(june.ToPayKwh, Is.EqualTo(50).Within(1e-9));
                Assert.That(june.EnergyCost, Is.EqualTo(25).Within(1e-9));
                Assert.That(june.SurplusAfterKwh, Is.Zero);
            });
        }

        [Test]
        public void NetMetering_PeriodInProgressShowsWhatIsLostAtItsReading()
        {
            // The reading closing June is on 1.07.2025: surplus from 10.06.2024 is older than 365 days then,
            // so it does not offset June at all and is shown as lost.
            var records = new[]
            {
                Hour(new DateTime(2024, 6, 10, 12, 0, 0), fed: 100),
                Hour(new DateTime(2025, 6, 5, 18, 0, 0), taken: 10),
            };

            var result = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1)),
                NetMeteringCoefficient = 0.8,
                Prices = [Prices(new DateTime(2024, 1, 1))]
            });

            var last = result.Periods[^1];
            Assert.Multiple(() =>
            {
                Assert.That(last.IsComplete, Is.False);
                Assert.That(last.DataTo, Is.EqualTo(new DateTime(2025, 6, 5, 19, 0, 0)));
                Assert.That(last.ExpiredKwh, Is.EqualTo(80).Within(1e-9));
                Assert.That(last.ToPayKwh, Is.EqualTo(10).Within(1e-9));
            });
        }

        [Test]
        public void NetMetering_PerZone_OwnZoneFirstThenTheOther()
        {
            // G12 in January: 10:00 is the day zone, 23:00 the night zone.
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 10, 10, 0, 0), taken: 10, fed: 12.5),
                Hour(new DateTime(2025, 1, 10, 23, 0, 0), taken: 10),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0)),
            };

            BillPeriod Settle(ZoneBalancing balancing) => BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1), TariffGroup.G12, balancing: balancing),
                NetMeteringCoefficient = 0.8,
                Prices = [Prices(new DateTime(2025, 1, 1), energy: 1.0, energyLow: 0.5)]
            }).Periods.Single();

            var perZone = Settle(ZoneBalancing.PerZone);
            var joint = Settle(ZoneBalancing.Joint);

            Assert.Multiple(() =>
            {
                // 10 kWh of day surplus offsets the day zone, the night is paid.
                Assert.That(perZone.ToPayByZone[(int)TariffZone.High], Is.Zero);
                Assert.That(perZone.ToPayByZone[(int)TariffZone.Low], Is.EqualTo(10).Within(1e-9));
                Assert.That(perZone.EnergyCost, Is.EqualTo(5).Within(1e-9));

                // Together: 10 kWh left, split in half.
                Assert.That(joint.ToPayByZone[(int)TariffZone.High], Is.EqualTo(5).Within(1e-9));
                Assert.That(joint.ToPayByZone[(int)TariffZone.Low], Is.EqualTo(5).Within(1e-9));
                Assert.That(joint.EnergyCost, Is.EqualTo(7.5).Within(1e-9));
            });
        }

        [Test]
        public void NetMetering_NightSurplusOffsetsTheDayZoneWhenItsOwnIsUsedUp()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 10, 10, 0, 0), taken: 10),
                Hour(new DateTime(2025, 1, 10, 23, 0, 0), fed: 10),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0)),
            };

            var period = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1), TariffGroup.G12),
                NetMeteringCoefficient = 0.8,
                Prices = [Prices(new DateTime(2025, 1, 1))]
            }).Periods.Single();

            Assert.That(period.ToPayByZone[(int)TariffZone.High], Is.EqualTo(2).Within(1e-9));
        }

        [Test]
        public void Costs_VariableFixedAndVat()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 1, 0, 0, 0), taken: 60),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0), taken: 40),
            };
            var prices = new TariffPrices
            {
                ValidFrom = new DateTime(2025, 1, 1),
                EnergyHigh = 0.5,
                NetworkHigh = 0.2,
                Quality = 0.03,
                NetworkFixed = 10,
                VatPercent = 23
            };

            var period = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1)),
                Prices = [prices]
            }).Periods.Single();

            Assert.Multiple(() =>
            {
                Assert.That(period.IsComplete, Is.True);
                Assert.That(period.EnergyCost, Is.EqualTo(50).Within(1e-9));
                Assert.That(period.NetworkVariableCost, Is.EqualTo(20).Within(1e-9));
                Assert.That(period.OtherVariableCost, Is.EqualTo(3).Within(1e-9));
                Assert.That(period.FixedCost, Is.EqualTo(10).Within(1e-9));
                Assert.That(period.Net, Is.EqualTo(83).Within(1e-9));
                Assert.That(period.Vat, Is.EqualTo(19.09).Within(1e-9));
                Assert.That(period.Gross, Is.EqualTo(102.09).Within(1e-9));
            });
        }

        [Test]
        public void Costs_OzeAndCogenerationForAllTakenEnergy()
        {
            // As on the Enea invoices: the quality rate is paid for the energy left after the offset,
            // the OZE and cogeneration fees for all energy taken after balancing.
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 1, 18, 0, 0), taken: 100),
                Hour(new DateTime(2025, 1, 2, 12, 0, 0), fed: 100),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0)),
            };
            var prices = new TariffPrices
            {
                ValidFrom = new DateTime(2025, 1, 1),
                Quality = 0.03,
                Oze = 0.0073,
                Cogeneration = 0.003
            };

            var period = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1)),
                NetMeteringCoefficient = 0.8,
                Prices = [prices]
            }).Periods.Single();

            Assert.Multiple(() =>
            {
                Assert.That(period.ToPayKwh, Is.EqualTo(20).Within(1e-9));
                Assert.That(period.OtherVariableCost, Is.EqualTo(20 * 0.03 + 100 * 0.0103).Within(1e-9));
            });
        }

        [Test]
        public void Costs_FixedFeesOnlyForTheTimeCoveredByData()
        {
            // Data from 16.01 to the end of January: 16 of 31 days.
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 16, 0, 0, 0), taken: 1),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0), taken: 1),
            };
            var prices = new TariffPrices { ValidFrom = new DateTime(2025, 1, 1), NetworkFixed = 31 };

            var period = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1)),
                Prices = [prices]
            }).Periods.Single();

            Assert.Multiple(() =>
            {
                Assert.That(period.DataFrom, Is.EqualTo(new DateTime(2025, 1, 16)));
                Assert.That(period.FixedCost, Is.EqualTo(16).Within(1e-9));
            });
        }

        [Test]
        public void Costs_PriceChangeInsideThePeriodIsWeightedByConsumption()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 5, 18, 0, 0), taken: 10),
                Hour(new DateTime(2025, 1, 10, 12, 0, 0), fed: 12.5),
                Hour(new DateTime(2025, 1, 20, 18, 0, 0), taken: 10),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0)),
            };

            var period = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1)),
                NetMeteringCoefficient = 0.8,
                Prices = [Prices(new DateTime(2025, 1, 1), energy: 0.5), Prices(new DateTime(2025, 1, 16), energy: 1.0)]
            }).Periods.Single();

            Assert.Multiple(() =>
            {
                Assert.That(period.ToPayKwh, Is.EqualTo(10).Within(1e-9));
                Assert.That(period.EnergyCost, Is.EqualTo(7.5).Within(1e-9));
            });
        }

        [Test]
        public void NetBilling_DepositPaysOnlyForEnergy()
        {
            var records = new[]
            {
                Hour(new DateTime(2025, 1, 10, 18, 0, 0), taken: 100),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0)),
            };
            var prices = new TariffPrices { ValidFrom = new DateTime(2025, 1, 1), EnergyHigh = 0.5, NetworkHigh = 0.2 };

            BillPeriod Settle(double deposit) => BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1), system: SettlementSystem.NetBilling),
                Prices = [prices],
                DepositByDay = new Dictionary<DateTime, double> { [new DateTime(2025, 1, 10)] = deposit }
            }).Periods.Single();

            var small = Settle(30);
            var large = Settle(80);

            Assert.Multiple(() =>
            {
                Assert.That(small.ToPayKwh, Is.EqualTo(100));
                Assert.That(small.DepositUsed, Is.EqualTo(30).Within(1e-9));
                Assert.That(small.Net, Is.EqualTo(50 - 30 + 20).Within(1e-9));

                Assert.That(large.DepositUsed, Is.EqualTo(50).Within(1e-9));
                Assert.That(large.DepositAfter, Is.EqualTo(30).Within(1e-9));
                Assert.That(large.Net, Is.EqualTo(20).Within(1e-9));
            });
        }

        [Test]
        public void NetBilling_DepositOlderThan12MonthsExpires()
        {
            var records = new[]
            {
                Hour(new DateTime(2024, 1, 10, 12, 0, 0), fed: 10),
                Hour(new DateTime(2025, 1, 31, 23, 0, 0), taken: 10),
            };

            var result = BillingCalculator.Calculate(new BillingInput
            {
                Records = records,
                Settings = Settings(1, new DateTime(2025, 1, 1), system: SettlementSystem.NetBilling),
                Prices = [Prices(new DateTime(2024, 1, 1))],
                DepositByDay = new Dictionary<DateTime, double> { [new DateTime(2024, 1, 10)] = 20 }
            });

            var january2025 = result.Periods[^1];
            Assert.Multiple(() =>
            {
                Assert.That(january2025.Start, Is.EqualTo(new DateTime(2025, 1, 1)));
                Assert.That(january2025.DepositExpired, Is.EqualTo(20).Within(1e-9));
                Assert.That(january2025.DepositUsed, Is.Zero);
            });
        }
    }
}
