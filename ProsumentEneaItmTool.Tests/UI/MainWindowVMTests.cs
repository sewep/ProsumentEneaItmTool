using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Calculations;
using ProsumentEneaItmTool.Model.DataBase;
using ProsumentEneaItmTool.Model.Export;
using ProsumentEneaItmTool.Model.ImportSource;
using ProsumentEneaItmTool.Model.NetBilling;
using ProsumentEneaItmTool.UI;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.Tests.UI
{
    internal class MainWindowVMTests
    {
        private sealed class FakeLoader : IFileEneaCsvLoader
        {
            public ParseResult Result { get; set; } = new([], []);
            public List<string> LoadedFiles { get; } = [];

            public ParseResult Load(IReadOnlyCollection<string> filePaths)
            {
                LoadedFiles.AddRange(filePaths);
                return Result;
            }
        }

        private sealed class FakeExporter : ICsvExporter
        {
            public List<string> ExportedFiles { get; } = [];
            public NetBillingResult? NetBilling { get; private set; }

            public void Export(string filePath, IPowerCalculation calculation, NetBillingResult? netBilling)
            {
                ExportedFiles.Add(filePath);
                NetBilling = netBilling;
            }
        }

        private sealed class FakeData : IEnergyDataExtractor, IEnergyDataUpdater
        {
            public List<ImportFileRecord> Stored { get; } = [];

            public Task<List<ImportFileRecord>> GetAllItemsAsync() => Task.FromResult(Stored.ToList());

            public Task<(DateTime, DateTime)> GetDateRangesAsync() =>
                Task.FromResult(Stored.Count == 0
                    ? (DateTime.Today, DateTime.Today)
                    : (Stored.Min(x => x.Date), Stored.Max(x => x.Date)));

            public Task<List<ImportFileRecord>> GetItemsByDateRangesAsync(DateTime dateFrom, DateTime dateTo) =>
                Task.FromResult(Stored.Where(x => x.Date.Date >= dateFrom.Date && x.Date.Date <= dateTo.Date).OrderBy(x => x.Date).ToList());

            public Task AddOrUpdateDataAsync(List<ImportFileRecord> records)
            {
                Stored.RemoveAll(x => records.Any(r => r.Date == x.Date));
                Stored.AddRange(records);
                return Task.CompletedTask;
            }

            public Task ClearAllDataAsync()
            {
                Stored.Clear();
                return Task.CompletedTask;
            }
        }

        private sealed class FakeDialogs : IUserDialogs
        {
            public bool ConfirmAnswer { get; set; }
            public string[]? FilesToOpen { get; set; }
            public string? FileToSave { get; set; }
            public string? SuggestedFileName { get; private set; }
            public List<string> Informations { get; } = [];
            public List<string> Errors { get; } = [];
            public List<string> Warnings { get; } = [];
            public void ShowError(string message) => Errors.Add(message);
            public void ShowWarning(string message) => Warnings.Add(message);
            public void ShowInformation(string message) => Informations.Add(message);
            public bool Confirm(string message) => ConfirmAnswer;
            public string[]? AskForCsvFilesToOpen() => FilesToOpen;

            public string? AskForCsvFileToSave(string defaultFileName)
            {
                SuggestedFileName = defaultFileName;
                return FileToSave;
            }

            public string? AskForPdfFileToSave(string defaultFileName)
            {
                SuggestedFileName = defaultFileName;
                return FileToSave;
            }

            public List<string> OpenedFiles { get; } = [];

            public void OpenFile(string path) => OpenedFiles.Add(path);
        }

        internal sealed class FakeBillingStore : IBillingStore
        {
            public BillingSettings Settings { get; set; } = new();
            public List<TariffPrices> Prices { get; } = [TariffPrices.Default2025()];

            public Task<BillingSettings> GetSettingsAsync() => Task.FromResult(Settings);
            public Task SaveSettingsAsync(BillingSettings settings) => Task.CompletedTask;
            public Task<List<TariffPrices>> GetPricesAsync() => Task.FromResult(Prices.ToList());
            public Task<int> SavePricesAsync(TariffPrices prices) => Task.FromResult(prices.Id);
            public Task DeletePricesAsync(int id) => Task.CompletedTask;
        }

        internal sealed class FakePriceStore : IMarketPriceStore
        {
            public List<RcePrice> Rce { get; } = [];
            public Dictionary<DateTime, double> Rcem { get; } = [];

            public Task<List<RcePrice>> GetRcePricesAsync(DateTime from, DateTime to) =>
                Task.FromResult(Rce.Where(x => x.Hour >= from && x.Hour <= to).ToList());

            public Task<HashSet<DateTime>> GetDaysWithRcePricesAsync(DateTime dayFrom, DateTime dayTo) =>
                Task.FromResult(Rce.Select(x => x.Hour.Date).ToHashSet());

            public Task SaveRcePricesAsync(IReadOnlyCollection<RcePrice> prices)
            {
                Rce.AddRange(prices);
                return Task.CompletedTask;
            }

            public Task<List<RcemPrice>> GetRcemPricesAsync() =>
                Task.FromResult(Rcem.Select(x => new RcemPrice { Month = x.Key, PricePlnMwh = x.Value }).ToList());

            public Task SetRcemPriceAsync(DateTime month, double? pricePlnMwh)
            {
                if (pricePlnMwh is double price)
                {
                    Rcem[month] = price;
                }
                else
                {
                    Rcem.Remove(month);
                }

                return Task.CompletedTask;
            }
        }

        internal sealed class FakeInvoiceStore : IInvoiceStore
        {
            public List<Invoice> Stored { get; } = [];

            public Task<List<Invoice>> GetAllAsync() => Task.FromResult(Stored.OrderBy(x => x.From).ToList());

            public Task<int> AddAsync(Invoice invoice)
            {
                invoice.Id = Stored.Count + 1;
                Stored.Add(invoice);
                return Task.FromResult(invoice.Id);
            }

            public Task DeleteAsync(int id)
            {
                Stored.RemoveAll(x => x.Id == id);
                return Task.CompletedTask;
            }
        }

        internal sealed class FakeUpdater : IRcePriceUpdater
        {
            public Func<DateTime, DateTime, int> OnDownload { get; set; } = (_, _) => 0;

            public Task<int> DownloadMissingAsync(DateTime dayFrom, DateTime dayTo, IProgress<string>? progress, CancellationToken cancellationToken) =>
                Task.FromResult(OnDownload(dayFrom, dayTo));
        }

        private FakeLoader _loader = null!;
        private FakePriceStore _prices = null!;
        private FakeData _data = null!;
        private FakeDialogs _dialogs = null!;
        private FakeExporter _exporter = null!;
        private FakeInvoiceStore _invoices = null!;

        [SetUp]
        public void SetUp()
        {
            _loader = new FakeLoader();
            _data = new FakeData();
            _dialogs = new FakeDialogs();
            _exporter = new FakeExporter();
            _prices = new FakePriceStore();
            _invoices = new FakeInvoiceStore();
        }

        private async Task<MainWindowVM> CreateAsync()
        {
            var billing = new BillingVM(new FakeBillingStore(), _prices, _dialogs);
            var vm = new MainWindowVM(_loader, _data, _data, new PowerCalculation(), _dialogs, _exporter,
                new NetBillingVM(_prices, new FakeUpdater(), _dialogs), billing, new StorageVM(billing, _dialogs), new ComparisonVM(billing, new FakeUpdater(), _dialogs), new ShiftVM(billing, _dialogs), new AnalysisVM(),
                new InvoicesVM(billing, _invoices, _dialogs));
            await vm.Initialization;
            return vm;
        }

        private static ImportFileRecord Record(DateTime date, double taken) => new()
        {
            Date = date,
            TakenVolumeAfterBanancing = taken,
            TakenVolumeBeforeBanancing = taken
        };

        [Test]
        public async Task Initialization_SelectsWholeStoredPeriod()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 0, 0), 1));
            _data.Stored.Add(Record(new DateTime(2024, 3, 1, 10, 0, 0), 2));

            var vm = await CreateAsync();

            Assert.Multiple(() =>
            {
                Assert.That(vm.DateFrom, Is.EqualTo(new DateTime(2024, 1, 1, 10, 0, 0)));
                Assert.That(vm.DateTo, Is.EqualTo(new DateTime(2024, 3, 1, 10, 0, 0)));
                Assert.That(vm.Records, Has.Count.EqualTo(2));
                Assert.That(vm.CalculationEnergyResults.ConsumedAfterBalancing, Is.EqualTo(3));
                Assert.That(vm.IsBusy, Is.False);
            });
        }

        [Test]
        public async Task DataGaps_FoundInAllDataAndShownOnRequest()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 59, 0), 1));
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 13, 59, 0), 1));

            var vm = await CreateAsync();
            vm.ShowDataGapsCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(vm.HasDataGaps, Is.True);
                Assert.That(vm.DataGapsSummary, Is.EqualTo("luki w danych: brak 2 godz."));
                Assert.That(_dialogs.Informations.Single(), Does.Contain("01.01.2024 11:00 – 01.01.2024 13:00   brak danych, 2 godz."));
            });
        }

        [Test]
        public async Task Invoices_AddedInvoiceIsComparedWithTheData()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 59, 0), 1));
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 11, 59, 0), 1));
            var vm = await CreateAsync();

            vm.Invoices.NewFrom = new DateTime(2024, 1, 1);
            vm.Invoices.NewTo = new DateTime(2024, 1, 1);
            vm.Invoices.NewConsumedKwh = 3;
            await vm.Invoices.AddCommand.ExecuteAsync(null);

            var row = vm.Invoices.Rows.Single();
            Assert.Multiple(() =>
            {
                Assert.That(_invoices.Stored, Has.Count.EqualTo(1));
                Assert.That(row.Consumed.Invoice, Is.EqualTo(3));
                Assert.That(row.Consumed.Calculated, Is.EqualTo(2));
                Assert.That(row.Consumed.IsMarked, Is.True);
                Assert.That(row.Fed.Invoice, Is.Null);
                Assert.That(row.Fed.IsMarked, Is.False);
                Assert.That(vm.Invoices.NewConsumedKwh, Is.Null);
            });
        }

        [Test]
        public async Task Invoices_WithoutValuesIsNotAdded()
        {
            var vm = await CreateAsync();

            vm.Invoices.NewFrom = new DateTime(2024, 1, 1);
            vm.Invoices.NewTo = new DateTime(2024, 1, 31);
            await vm.Invoices.AddCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(_invoices.Stored, Is.Empty);
                Assert.That(_dialogs.Informations.Single(), Does.Contain("co najmniej jedną wartość"));
            });
        }

        [Test]
        public async Task ExportReport_WritesThePdfAndOpensItOnRequest()
        {
            for (var hour = 0; hour < 24 * 40; hour++)
            {
                _data.Stored.Add(Record(new DateTime(2024, 1, 1).AddHours(hour).AddMinutes(59), 0.5));
            }

            var vm = await CreateAsync();
            var path = Path.Combine(Path.GetTempPath(), $"report-test-{Guid.NewGuid():N}.pdf");
            _dialogs.FileToSave = path;
            _dialogs.ConfirmAnswer = true;

            try
            {
                await vm.ExportReportCommand.ExecuteAsync(null);

                Assert.Multiple(() =>
                {
                    Assert.That(_dialogs.Errors, Is.Empty);
                    Assert.That(_dialogs.SuggestedFileName, Is.EqualTo("Raport_2024-01-01_2024-02-09.pdf"));
                    Assert.That(File.ReadAllBytes(path).Take(4), Is.EqualTo("%PDF"u8.ToArray()));
                    Assert.That(_dialogs.OpenedFiles, Is.EqualTo(new[] { path }));
                });
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public async Task ExportReport_CancelledWritesNothing()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 59, 0), 1));
            var vm = await CreateAsync();
            _dialogs.FileToSave = null;

            await vm.ExportReportCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(_dialogs.Errors, Is.Empty);
                Assert.That(_dialogs.OpenedFiles, Is.Empty);
            });
        }

        [Test]
        public async Task DataGaps_NoneInCompleteData()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 59, 0), 1));
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 11, 59, 0), 1));

            var vm = await CreateAsync();

            Assert.Multiple(() =>
            {
                Assert.That(vm.HasDataGaps, Is.False);
                Assert.That(vm.DataGapsSummary, Is.EqualTo("dane bez luk"));
            });
        }

        [Test]
        public void DescribeGapsShortly_SumsBothKinds()
        {
            var day = new DateTime(2024, 1, 1);
            var gaps = new[]
            {
                new DataGap(DataGapKind.Missing, day, day.AddHours(5)),
                new DataGap(DataGapKind.Zeros, day.AddDays(1), day.AddDays(1).AddHours(4)),
                new DataGap(DataGapKind.Missing, day.AddDays(2), day.AddDays(2).AddHours(1)),
            };

            Assert.That(MainWindowVM.DescribeGapsShortly(gaps), Is.EqualTo("luki w danych: brak 6 godz., zera przez 4 godz."));
        }

        [Test]
        public async Task Billing_UsesAllDataAndTheOpustCoefficient()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 0, 0), 1));
            _data.Stored.Add(Record(new DateTime(2025, 3, 1, 10, 0, 0), 2));

            var vm = await CreateAsync();
            vm.DateFrom = new DateTime(2025, 1, 1);
            await vm.Initialization;
            vm.FreeEnergyCoefficient = 0.7;

            Assert.Multiple(() =>
            {
                // Default settings: 12-month periods with a reading on 1.01.
                Assert.That(vm.Billing.Periods.Select(x => x.Period.Start), Is.EqualTo(new[] { new DateTime(2025, 1, 1), new DateTime(2024, 1, 1) }));
                Assert.That(vm.Billing.Periods.Sum(x => x.Period.ConsumedKwh), Is.EqualTo(3));
                Assert.That(vm.Billing.NetMeteringCoefficient, Is.EqualTo(0.7));
            });
        }

        [Test]
        public async Task ClearAllData_DoesNothingWhenNotConfirmed()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1), 1));
            var vm = await CreateAsync();
            _dialogs.ConfirmAnswer = false;

            await vm.ClearAllDataCommand.ExecuteAsync(null);

            Assert.That(_data.Stored, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task ClearAllData_RemovesDataWhenConfirmed()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1), 1));
            var vm = await CreateAsync();
            _dialogs.ConfirmAnswer = true;

            await vm.ClearAllDataCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(_data.Stored, Is.Empty);
                Assert.That(vm.Records, Is.Empty);
            });
        }

        [Test]
        public async Task LoadFromFile_StoresRecordsAndShowsWarnings()
        {
            var vm = await CreateAsync();
            _dialogs.FilesToOpen = ["a.csv", "b.csv"];
            _loader.Result = new ParseResult([Record(new DateTime(2024, 5, 1, 1, 0, 0), 4)], ["zły wiersz"]);

            await vm.LoadFromFileCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(_loader.LoadedFiles, Is.EqualTo(new[] { "a.csv", "b.csv" }));
                Assert.That(_data.Stored, Has.Count.EqualTo(1));
                Assert.That(vm.Records, Has.Count.EqualTo(1));
                Assert.That(_dialogs.Warnings, Has.Count.EqualTo(1));
                Assert.That(_dialogs.Warnings[0], Does.Contain("zły wiersz"));
                Assert.That(_dialogs.Errors, Is.Empty);
            });
        }

        [Test]
        public async Task LoadFromFile_CancelledDialogDoesNothing()
        {
            var vm = await CreateAsync();
            _dialogs.FilesToOpen = null;

            await vm.LoadFromFileCommand.ExecuteAsync(null);

            Assert.Multiple(() =>
            {
                Assert.That(_loader.LoadedFiles, Is.Empty);
                Assert.That(_data.Stored, Is.Empty);
                Assert.That(_dialogs.Warnings, Is.Empty);
                Assert.That(_dialogs.Errors, Is.Empty);
            });
        }

        [Test]
        public async Task ImportFiles_ImportsDroppedFiles()
        {
            var vm = await CreateAsync();
            _loader.Result = new ParseResult([Record(new DateTime(2024, 5, 1, 1, 0, 0), 4)], []);

            await vm.ImportFilesCommand.ExecuteAsync(["dropped.csv"]);

            Assert.Multiple(() =>
            {
                Assert.That(_loader.LoadedFiles, Is.EqualTo(new[] { "dropped.csv" }));
                Assert.That(_data.Stored, Has.Count.EqualTo(1));
                Assert.That(_dialogs.Warnings, Is.Empty);
            });
        }

        [Test]
        public async Task ExportToCsv_SavesToChosenFileWithSuggestedName()
        {
            _data.Stored.Add(Record(new DateTime(2024, 1, 1, 10, 0, 0), 1));
            _data.Stored.Add(Record(new DateTime(2024, 3, 1, 10, 0, 0), 2));
            var vm = await CreateAsync();
            vm.Aggregation = Aggregation.Month;
            _dialogs.FileToSave = @"C:\eksport.csv";

            vm.ExportToCsvCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(_dialogs.SuggestedFileName, Is.EqualTo("Prosument_2024-01-01_2024-03-01_miesiace.csv"));
                Assert.That(_exporter.ExportedFiles, Is.EqualTo(new[] { @"C:\eksport.csv" }));
                Assert.That(_exporter.NetBilling?.Periods.Select(x => x.Time), Is.EqualTo(new[] { new DateTime(2024, 1, 1), new DateTime(2024, 3, 1) }));
            });
        }

        [Test]
        public async Task ExportToCsv_WithoutDataOnlyInforms()
        {
            var vm = await CreateAsync();
            _dialogs.FileToSave = @"C:\eksport.csv";

            vm.ExportToCsvCommand.Execute(null);

            Assert.Multiple(() =>
            {
                Assert.That(_exporter.ExportedFiles, Is.Empty);
                Assert.That(_dialogs.Informations, Has.Count.EqualTo(1));
            });
        }

        [Test]
        public async Task NetBilling_IsUpdatedWithSelectedRangeAndStoredPrices()
        {
            _data.Stored.Add(new ImportFileRecord { Date = new DateTime(2025, 7, 1, 12, 59, 0), FedVolumeAfterBanancing = 10 });
            _prices.Rce.Add(new RcePrice { Hour = new DateTime(2025, 7, 1, 12, 0, 0), PricePlnMwh = 500 });
            _prices.Rcem[new DateTime(2025, 7, 1)] = 300;

            var vm = await CreateAsync();

            var total = vm.NetBilling.Result.Total;
            Assert.Multiple(() =>
            {
                Assert.That(total.ValueRce, Is.EqualTo(10 * 0.5 * 1.23).Within(1e-9));
                Assert.That(total.ValueRcem, Is.EqualTo(10 * 0.3 * 1.23).Within(1e-9));
                Assert.That(vm.NetBilling.Months, Has.Count.EqualTo(1));
            });
        }

        [Test]
        public async Task NetBilling_EnteredRcemIsStoredAndRecalculated()
        {
            _data.Stored.Add(new ImportFileRecord { Date = new DateTime(2025, 7, 1, 12, 59, 0), FedVolumeAfterBanancing = 10 });
            var vm = await CreateAsync();
            vm.NetBilling.DepositCoefficient = 1.0;

            vm.NetBilling.Months[0].RcemPricePlnMwh = 200;
            await Task.Yield();

            Assert.Multiple(() =>
            {
                Assert.That(_prices.Rcem[new DateTime(2025, 7, 1)], Is.EqualTo(200));
                Assert.That(vm.NetBilling.Result.Total.ValueRcem, Is.EqualTo(2).Within(1e-9));
                Assert.That(vm.NetBilling.Months[0].Period.ValueRcem, Is.EqualTo(2).Within(1e-9));
            });
        }

        [Test]
        public async Task DateFrom_AfterDateTo_MovesDateTo()
        {
            var vm = await CreateAsync();
            vm.DateTo = new DateTime(2024, 1, 10);

            vm.DateFrom = new DateTime(2024, 2, 1);

            Assert.That(vm.DateTo, Is.EqualTo(new DateTime(2024, 2, 1)));
        }

        [Test]
        public async Task DateTo_BeforeDateFrom_MovesDateFrom()
        {
            var vm = await CreateAsync();
            vm.DateFrom = new DateTime(2024, 2, 1);

            vm.DateTo = new DateTime(2024, 1, 10);

            Assert.That(vm.DateFrom, Is.EqualTo(new DateTime(2024, 1, 10)));
        }

        [TestCase(-0.1)]
        [TestCase(1.1)]
        public async Task FreeEnergyCoefficient_OutOfRangeIsRejected(double value)
        {
            var vm = await CreateAsync();

            Assert.Multiple(() =>
            {
                Assert.That(() => vm.FreeEnergyCoefficient = value, Throws.InstanceOf<ArgumentOutOfRangeException>());
                Assert.That(vm.FreeEnergyCoefficient, Is.EqualTo(0.8));
            });
        }

        [Test]
        public async Task FreeEnergyCoefficient_RecalculatesResults()
        {
            _data.Stored.Add(new ImportFileRecord { Date = new DateTime(2024, 1, 1), FedVolumeAfterBanancing = 10 });
            var vm = await CreateAsync();

            vm.FreeEnergyCoefficient = 0.7;

            Assert.That(vm.CalculationEnergyResults.FreeToUseAfterBalancing, Is.EqualTo(7).Within(1e-9));
        }
    }
}
