using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;
using ProsumentEneaItmTool.Model.Calculations;
using ProsumentEneaItmTool.Model.DataBase;
using ProsumentEneaItmTool.Model.Export;
using ProsumentEneaItmTool.Model.ImportSource;
using ProsumentEneaItmTool.Model.Report;
using ProsumentEneaItmTool.UI.CustomControls;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.UI
{
    internal class MainWindowVM : ObservableObject
    {
        private const int MaxWarningRowsShown = 20;

        private readonly IFileEneaCsvLoader _fileEneaCsvLoader;
        private readonly IEnergyDataExtractor _energyDataExtractor;
        private readonly IEnergyDataUpdater _energyDataUpdater;
        private readonly IPowerCalculation _powerCalculation;
        private readonly IUserDialogs _userDialogs;
        private readonly ICsvExporter _csvExporter;

        // Database operations run one at a time, so an import is finished before the data is reloaded.
        private readonly SemaphoreSlim _dataBaseLock = new(1, 1);

        private DateTime _dateFrom;
        private DateTime _dateTo;
        private List<ImportFileRecord> _records = [];
        private int _isBusyCounter = 0;
        private int _recordsRequestId = 0;
        private List<DataGap> _dataGaps = [];

        public MainWindowVM(IFileEneaCsvLoader fileEneaCsvLoader,
                            IEnergyDataExtractor energyDataExtractor,
                            IEnergyDataUpdater energyDataUpdater,
                            IPowerCalculation powerCalculation,
                            IUserDialogs userDialogs,
                            ICsvExporter csvExporter,
                            NetBillingVM netBilling,
                            BillingVM billing,
                            StorageVM storage,
                            ComparisonVM comparison,
                            ShiftVM shift,
                            AnalysisVM analysis,
                            InvoicesVM invoices)
        {
            _fileEneaCsvLoader = fileEneaCsvLoader;
            _energyDataExtractor = energyDataExtractor;
            _energyDataUpdater = energyDataUpdater;
            _powerCalculation = powerCalculation;
            _userDialogs = userDialogs;
            _csvExporter = csvExporter;
            NetBilling = netBilling;
            Billing = billing;
            Storage = storage;
            Comparison = comparison;
            Shift = shift;
            Analysis = analysis;
            Invoices = invoices;
            Billing.NetMeteringCoefficient = _powerCalculation.FreeEnergyCoefficient;
            Billing.DepositCoefficient = NetBilling.DepositCoefficient;
            NetBilling.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(NetBillingVM.DepositCoefficient))
                {
                    Billing.DepositCoefficient = NetBilling.DepositCoefficient;
                }
            };
            // Downloaded RCE prices change the net-billing deposit.
            NetBilling.ResultUpdated += (_, _) =>
            {
                if (Billing.IsNetBilling)
                {
                    _ = Billing.RefreshMarketPricesAsync();
                }
            };

            // A year of hourly data is easier to read and faster to draw by days.
            _powerCalculation.Aggregation = Aggregation.Day;

            LoadFromFileCommand = new AsyncRelayCommand(LoadFromFileAsync, () => !IsBusy);
            ImportFilesCommand = new AsyncRelayCommand<string[]?>(ImportFilesAsync, _ => !IsBusy);
            ExportToCsvCommand = new RelayCommand(ExportToCsv, () => !IsBusy);
            ClearAllDataCommand = new AsyncRelayCommand(ClearAllDataAsync, () => !IsBusy);
            SetLastYearCommand = new AsyncRelayCommand(() => RunAsync(SetLastYearAsync), () => !IsBusy);
            SetEntireEnteredTimePeriodCommand = new AsyncRelayCommand(() => RunAsync(SelectFullDateRangesAsync), () => !IsBusy);
            ShowDataGapsCommand = new RelayCommand(ShowDataGaps);
            ExportReportCommand = new AsyncRelayCommand(ExportReportAsync, () => !IsBusy);

            Initialization = RunAsync(InitializeAsync);
        }

        /// <summary>
        /// Loading of the initial data started in the constructor.
        /// </summary>
        public Task Initialization { get; }

        public DateTime DateFrom
        {
            get => _dateFrom;
            set
            {
                if (!SetProperty(ref _dateFrom, value))
                {
                    return;
                }

                if (_dateTo < _dateFrom)
                {
                    SetProperty(ref _dateTo, _dateFrom, nameof(DateTo));
                }

                _ = RunAsync(UseSelectedRangeAsync);
            }
        }

        public DateTime DateTo
        {
            get => _dateTo;
            set
            {
                if (!SetProperty(ref _dateTo, value))
                {
                    return;
                }

                if (_dateFrom > _dateTo)
                {
                    SetProperty(ref _dateFrom, _dateTo, nameof(DateFrom));
                }

                _ = RunAsync(UseSelectedRangeAsync);
            }
        }

        public bool IsBusy => _isBusyCounter > 0;

        public CalculationEnergyResults CalculationEnergyResults => _powerCalculation.CalculationEnergyResults;

        public double FreeEnergyCoefficient
        {
            get => _powerCalculation.FreeEnergyCoefficient;
            set
            {
                // The binding shows the exception message as a validation error.
                if (value is < 0 or > 1)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "Współczynnik musi być z zakresu od 0 do 1.");
                }

                if (_powerCalculation.FreeEnergyCoefficient == value)
                {
                    return;
                }

                _powerCalculation.FreeEnergyCoefficient = value;
                OnPropertyChanged();
                Recalculate();
                Billing.NetMeteringCoefficient = value;
            }
        }

        public IPowerCalculation PowerCalculation => _powerCalculation;

        public ChartOptions ChartOptions { get; } = new();

        public NetBillingVM NetBilling { get; }

        public BillingVM Billing { get; }

        public StorageVM Storage { get; }

        public ComparisonVM Comparison { get; }

        public ShiftVM Shift { get; }

        public AnalysisVM Analysis { get; }

        public InvoicesVM Invoices { get; }

        public Aggregation Aggregation
        {
            get => _powerCalculation.Aggregation;
            set
            {
                if (_powerCalculation.Aggregation == value)
                {
                    return;
                }

                _powerCalculation.Aggregation = value;
                OnPropertyChanged();
                Recalculate();
            }
        }

        public List<ImportFileRecord> Records
        {
            get => _records;
            private set
            {
                _records = value;
                OnPropertyChanged();
                Recalculate();
                Analysis.Update(value);
            }
        }

        public IAsyncRelayCommand LoadFromFileCommand { get; }

        /// <summary>
        /// Imports the given files, used for files dropped on the window.
        /// </summary>
        public IAsyncRelayCommand<string[]?> ImportFilesCommand { get; }

        public IRelayCommand ExportToCsvCommand { get; }

        public IAsyncRelayCommand ClearAllDataCommand { get; }

        public IAsyncRelayCommand SetLastYearCommand { get; }

        public IAsyncRelayCommand SetEntireEnteredTimePeriodCommand { get; }

        public IRelayCommand ShowDataGapsCommand { get; }

        public IAsyncRelayCommand ExportReportCommand { get; }

        /// <summary>
        /// Missing hours and runs of zero readings in all imported data.
        /// </summary>
        public IReadOnlyList<DataGap> DataGaps => _dataGaps;

        public bool HasDataGaps => _dataGaps.Count > 0;

        public string DataGapsSummary => DescribeGapsShortly(_dataGaps);

        private async Task ExportReportAsync()
        {
            if (_records.Count == 0 && Billing.Result.Periods.Count == 0)
            {
                _userDialogs.ShowInformation("Brak danych do raportu. Najpierw zaimportuj pliki CSV z Enea.");
                return;
            }

            var filePath = _userDialogs.AskForPdfFileToSave($"Raport_{DateFrom:yyyy-MM-dd}_{DateTo:yyyy-MM-dd}.pdf");
            if (filePath is null)
            {
                return;
            }

            // Everything is copied here, on the UI thread; the charts and the document are made in the background.
            var totals = CalculationEnergyResults;
            var input = new ReportInput(
                DateFrom.Date,
                DateTo.Date,
                _records,
                new CalculationEnergyResults
                {
                    ConsumedAfterBalancing = totals.ConsumedAfterBalancing,
                    ConsumedBeforeBalancing = totals.ConsumedBeforeBalancing,
                    FedAfterBalancing = totals.FedAfterBalancing,
                    FedBeforeBalancing = totals.FedBeforeBalancing,
                    DifferenceAfterBalancing = totals.DifferenceAfterBalancing,
                    DifferenceBeforeBalancing = totals.DifferenceBeforeBalancing,
                    FreeToUseAfterBalancing = totals.FreeToUseAfterBalancing,
                    FreeToUseBeforeBalancing = totals.FreeToUseBeforeBalancing
                },
                Billing.SettingsDescription,
                Billing.ReportReadouts(),
                Billing.Result.Periods.AsEnumerable().Reverse().ToList(),
                Billing.IsNetMetering,
                Invoices.Rows.Select(x => x.Comparison).ToList(),
                _dataGaps);

            var saved = false;
            await RunAsync(async () =>
            {
                try
                {
                    await Task.Run(() =>
                    {
                        var data = ReportBuilder.Build(input);
                        using var stream = File.Create(filePath);
                        ReportDocument.Generate(data, stream);
                    });
                    saved = true;
                }
                catch (IOException e)
                {
                    _userDialogs.ShowError($"Nie udało się zapisać raportu. Jeśli plik jest otwarty w innym programie, zamknij go i spróbuj ponownie.\r\n\r\n{e.Message}");
                }
            });

            if (saved && _userDialogs.Confirm($"Raport zapisany:\r\n{filePath}\r\n\r\nOtworzyć go teraz?"))
            {
                _userDialogs.OpenFile(filePath);
            }
        }

        private Task LoadFromFileAsync()
        {
            return ImportFilesAsync(_userDialogs.AskForCsvFilesToOpen());
        }

        private async Task ImportFilesAsync(string[]? filePaths)
        {
            if (filePaths is null || filePaths.Length == 0)
            {
                return;
            }

            var parseResult = _fileEneaCsvLoader.Load(filePaths);

            if (parseResult.Warnings.Count > 0)
            {
                ShowParseWarnings(parseResult);
            }

            if (parseResult.Records.Count == 0)
            {
                return;
            }

            await RunAsync(async () =>
            {
                await RunDataBaseAsync(() => _energyDataUpdater.AddOrUpdateDataAsync(parseResult.Records.ToList()));
                await SelectFullDateRangesAsync();
                await ReloadBillingAsync();
            });
        }

        private void ExportToCsv()
        {
            if (_records.Count == 0)
            {
                _userDialogs.ShowInformation("Brak danych w wybranym okresie.");
                return;
            }

            var aggregationName = Aggregation switch
            {
                Aggregation.Day => "dni",
                Aggregation.Month => "miesiace",
                _ => "godziny"
            };
            var defaultFileName = $"Prosument_{DateFrom:yyyy-MM-dd}_{DateTo:yyyy-MM-dd}_{aggregationName}.csv";

            var filePath = _userDialogs.AskForCsvFileToSave(defaultFileName);
            if (filePath is null)
            {
                return;
            }

            try
            {
                _csvExporter.Export(filePath, _powerCalculation, NetBilling.CalculateFor(Aggregation));
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się zapisać pliku.\r\n\r\n{e.Message}");
            }
        }

        private async Task ClearAllDataAsync()
        {
            if (!_userDialogs.Confirm("Czy na pewno usunąć wszystkie zaimportowane dane?\r\n\r\nTej operacji nie można cofnąć."))
            {
                return;
            }

            await RunAsync(async () =>
            {
                await RunDataBaseAsync(_energyDataUpdater.ClearAllDataAsync);
                await SelectFullDateRangesAsync();
                await ReloadBillingAsync();
            });
        }

        private async Task InitializeAsync()
        {
            await SelectFullDateRangesAsync();
            await Billing.LoadAsync();
            await Invoices.LoadAsync();
            await ReloadBillingAsync();
        }

        /// <summary>
        /// The bills need all imported data, not only the selected range.
        /// </summary>
        private async Task ReloadBillingAsync()
        {
            var records = await RunDataBaseAsync(_energyDataExtractor.GetAllItemsAsync);
            _dataGaps = await Task.Run(() => Model.Analysis.DataGaps.Find(records));
            OnPropertyChanged(nameof(DataGaps));
            OnPropertyChanged(nameof(HasDataGaps));
            OnPropertyChanged(nameof(DataGapsSummary));
            await Billing.UpdateAsync(records);
        }

        private async Task SetLastYearAsync()
        {
            var (_, dateTo) = await RunDataBaseAsync(_energyDataExtractor.GetDateRangesAsync);
            SetDateRange(dateTo.AddYears(-1), dateTo);
            await UseSelectedRangeAsync();
        }

        private async Task SelectFullDateRangesAsync()
        {
            var (dateFrom, dateTo) = await RunDataBaseAsync(_energyDataExtractor.GetDateRangesAsync);
            SetDateRange(dateFrom, dateTo);
            await UseSelectedRangeAsync();
        }

        private async Task UseSelectedRangeAsync()
        {
            var requestId = ++_recordsRequestId;
            var records = await RunDataBaseAsync(() => _energyDataExtractor.GetItemsByDateRangesAsync(DateFrom, DateTo));

            // A newer request has been started in the meantime, its result wins.
            if (requestId == _recordsRequestId)
            {
                Records = records;
                await NetBilling.UpdateAsync(records, DateFrom, DateTo);
            }
        }

        /// <summary>
        /// Sets both dates without triggering a separate reload for each of them.
        /// </summary>
        private void SetDateRange(DateTime dateFrom, DateTime dateTo)
        {
            SetProperty(ref _dateFrom, dateFrom, nameof(DateFrom));
            SetProperty(ref _dateTo, dateTo, nameof(DateTo));
        }

        private void Recalculate()
        {
            _powerCalculation.Calculate(_records);
            OnPropertyChanged(nameof(CalculationEnergyResults));
        }

        private void ShowDataGaps()
        {
            _userDialogs.ShowInformation(DescribeGaps(_dataGaps));
        }

        internal static string DescribeGapsShortly(IReadOnlyCollection<DataGap> gaps)
        {
            if (gaps.Count == 0)
            {
                return "dane bez luk";
            }

            var missing = gaps.Where(x => x.Kind == DataGapKind.Missing).Sum(x => x.Hours);
            var zeros = gaps.Where(x => x.Kind == DataGapKind.Zeros).Sum(x => x.Hours);
            var parts = new List<string>();
            if (missing > 0)
            {
                parts.Add($"brak {missing:N0} godz.");
            }

            if (zeros > 0)
            {
                parts.Add($"zera przez {zeros:N0} godz.");
            }

            return "luki w danych: " + string.Join(", ", parts);
        }

        internal static string DescribeGaps(IReadOnlyCollection<DataGap> gaps)
        {
            if (gaps.Count == 0)
            {
                return "W zaimportowanych danych nie brakuje żadnej godziny i nie ma podejrzanych ciągów zer.";
            }

            const int maxRows = 30;
            var rows = gaps.Take(maxRows).Select(x =>
            {
                var kind = x.Kind == DataGapKind.Missing ? "brak danych" : "same zera";
                return $"{x.From:dd.MM.yyyy HH:mm} – {x.To:dd.MM.yyyy HH:mm}   {kind}, {x.Hours:N0} godz.";
            });
            var more = gaps.Count > maxRows ? $"\r\n… i {gaps.Count - maxRows} więcej." : string.Empty;

            var explanations = new List<string>();
            if (gaps.Any(x => x.Kind == DataGapKind.Missing))
            {
                explanations.Add("Brak danych: godziny, których nie ma w żadnym pliku. Zaniżają rachunek, prognozę i wykresy; " +
                                 "zaimportuj plik z eBOK Enea obejmujący ten okres.");
            }

            if (gaps.Any(x => x.Kind == DataGapKind.Zeros))
            {
                explanations.Add($"Same zera: co najmniej {Model.Analysis.DataGaps.MinZeroHours} godziny z rzędu bez poboru i bez oddania. " +
                                 "Dom zawsze coś pobiera, więc to zwykle przerwa w zasilaniu albo w pracy licznika.");
            }

            return "Okresy, w których dane mogą być niepełne (cały zaimportowany okres):\r\n\r\n" +
                   string.Join("\r\n", rows) + more + "\r\n\r\n" +
                   string.Join("\r\n", explanations);
        }

        private void ShowParseWarnings(ParseResult parseResult)
        {
            var rows = string.Join("\r\n", parseResult.Warnings.Take(MaxWarningRowsShown));
            var more = parseResult.Warnings.Count > MaxWarningRowsShown
                ? $"\r\n… i {parseResult.Warnings.Count - MaxWarningRowsShown} więcej."
                : string.Empty;

            _userDialogs.ShowWarning(
                $"Nie udało się odczytać {parseResult.Warnings.Count} wierszy, zostaną pominięte. " +
                $"Poprawnie odczytano {parseResult.Records.Count} rekordów.\r\n\r\n{rows}{more}");
        }

        /// <summary>
        /// Runs a database operation off the UI thread, one at a time.
        /// </summary>
        private async Task<T> RunDataBaseAsync<T>(Func<Task<T>> operation)
        {
            await _dataBaseLock.WaitAsync();
            try
            {
                return await Task.Run(operation);
            }
            finally
            {
                _dataBaseLock.Release();
            }
        }

        private Task RunDataBaseAsync(Func<Task> operation)
        {
            return RunDataBaseAsync(async () =>
            {
                await operation();
                return true;
            });
        }

        /// <summary>
        /// Shows the busy indicator for the time of the action and reports its errors.
        /// </summary>
        private async Task RunAsync(Func<Task> action)
        {
            SetBusy(true);
            try
            {
                await action();
            }
            catch (Exception e)
            {
                _userDialogs.ShowError(e.ToString());
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SetBusy(bool busy)
        {
            _isBusyCounter += busy ? 1 : -1;
            OnPropertyChanged(nameof(IsBusy));

            LoadFromFileCommand?.NotifyCanExecuteChanged();
            ImportFilesCommand?.NotifyCanExecuteChanged();
            ExportToCsvCommand?.NotifyCanExecuteChanged();
            ClearAllDataCommand?.NotifyCanExecuteChanged();
            SetLastYearCommand?.NotifyCanExecuteChanged();
            SetEntireEnteredTimePeriodCommand?.NotifyCanExecuteChanged();
            ExportReportCommand?.NotifyCanExecuteChanged();
        }
    }
}
