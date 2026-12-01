using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Billing;
using ProsumentEneaItmTool.Model.Comparison;
using ProsumentEneaItmTool.Model.NetBilling;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// One settlement period in the table.
    /// </summary>
    public class BillPeriodRow
    {
        public BillPeriodRow(BillPeriod period)
        {
            Period = period;
        }

        public BillPeriod Period { get; }

        /// <summary>
        /// Last day of the period (the reading closes the period on the next day).
        /// </summary>
        public string PeriodText => $"{Period.Start:dd.MM.yyyy} – {Period.End.AddDays(-1):dd.MM.yyyy}";

        public string StateText => Period switch
        {
            { IsComplete: false } => $"w toku, dane do {Period.DataTo.AddHours(-1):dd.MM.yyyy}",
            _ when Period.DataFrom > Period.Start => $"rozliczony, dane od {Period.DataFrom:dd.MM.yyyy}",
            _ => "rozliczony"
        };

        public double CoveredKwh => Period.CoveredFromPeriodKwh + Period.CoveredFromEarlierKwh;

        public double DistributionVariableCost => Period.NetworkVariableCost + Period.OtherVariableCost;
    }

    /// <summary>
    /// Editable price set; every change is saved and recalculates the bills.
    /// </summary>
    public class TariffPricesRow : ObservableObject
    {
        private readonly TariffPrices _prices;
        private readonly Func<TariffPricesRow, Task> _changed;

        public TariffPricesRow(TariffPrices prices, Func<TariffPricesRow, Task> changed)
        {
            _prices = prices;
            _changed = changed;
        }

        public TariffPrices Prices => _prices;

        public DateTime ValidFrom
        {
            get => _prices.ValidFrom;
            set => Set(value.Date, () => _prices.ValidFrom, x => _prices.ValidFrom = x);
        }

        public double EnergyHigh { get => _prices.EnergyHigh; set => SetRate(value, () => _prices.EnergyHigh, x => _prices.EnergyHigh = x); }
        public double EnergyLow { get => _prices.EnergyLow; set => SetRate(value, () => _prices.EnergyLow, x => _prices.EnergyLow = x); }
        public double NetworkHigh { get => _prices.NetworkHigh; set => SetRate(value, () => _prices.NetworkHigh, x => _prices.NetworkHigh = x); }
        public double NetworkLow { get => _prices.NetworkLow; set => SetRate(value, () => _prices.NetworkLow, x => _prices.NetworkLow = x); }
        public double Quality { get => _prices.Quality; set => SetRate(value, () => _prices.Quality, x => _prices.Quality = x); }
        public double Oze { get => _prices.Oze; set => SetRate(value, () => _prices.Oze, x => _prices.Oze = x); }
        public double Cogeneration { get => _prices.Cogeneration; set => SetRate(value, () => _prices.Cogeneration, x => _prices.Cogeneration = x); }
        public double NetworkFixed { get => _prices.NetworkFixed; set => SetRate(value, () => _prices.NetworkFixed, x => _prices.NetworkFixed = x); }
        public double Transition { get => _prices.Transition; set => SetRate(value, () => _prices.Transition, x => _prices.Transition = x); }
        public double Subscription { get => _prices.Subscription; set => SetRate(value, () => _prices.Subscription, x => _prices.Subscription = x); }
        public double Capacity { get => _prices.Capacity; set => SetRate(value, () => _prices.Capacity, x => _prices.Capacity = x); }
        public double Trade { get => _prices.Trade; set => SetRate(value, () => _prices.Trade, x => _prices.Trade = x); }
        public double VatPercent { get => _prices.VatPercent; set => SetRate(value, () => _prices.VatPercent, x => _prices.VatPercent = x); }

        private void SetRate(double value, Func<double> get, Action<double> set)
        {
            // The binding shows the exception message as a validation error.
            if (value < 0 || double.IsNaN(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), "Stawka nie może być ujemna.");
            }

            Set(value, get, set);
        }

        private void Set<T>(T value, Func<T> get, Action<T> set, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(get(), value))
            {
                return;
            }

            set(value);
            OnPropertyChanged(propertyName);
            _ = _changed(this);
        }
    }

    /// <summary>
    /// Bills of the settlement periods for all imported data, with the user's tariff and settlement settings.
    /// </summary>
    internal class BillingVM : ObservableObject
    {
        private readonly IBillingStore _store;
        private readonly IMarketPriceStore _marketPriceStore;
        private readonly IUserDialogs _userDialogs;

        private BillingSettings _settings = new();
        private IReadOnlyList<ImportFileRecord> _records = [];
        private Dictionary<DateTime, double> _rceByHour = [];
        private Dictionary<DateTime, double> _rcemByMonth = [];
        private double _netMeteringCoefficient = 0.8;
        private double _depositCoefficient = NetBillingCalculator.DefaultDepositCoefficient;
        private BillingResult _result = new();
        private BillForecast? _forecast;
        private ForecastChart? _chart;
        private TariffPricesRow? _selectedPrices;
        private string _status = string.Empty;
        private int _updateRequestId;

        public BillingVM(IBillingStore store, IMarketPriceStore marketPriceStore, IUserDialogs userDialogs)
        {
            _store = store;
            _marketPriceStore = marketPriceStore;
            _userDialogs = userDialogs;

            AddPricesCommand = new AsyncRelayCommand(AddPricesAsync);
            RemovePricesCommand = new AsyncRelayCommand(RemovePricesAsync, () => SelectedPrices is not null && Prices.Count > 1);
        }

        public event EventHandler? ResultUpdated;

        public IReadOnlyList<int> PeriodLengths { get; } = [1, 2, 6, 12];

        public SettlementSystem System
        {
            get => _settings.System;
            set => SetSetting(_settings.System, value, x => _settings.System = x);
        }

        public bool IsNetMetering => System == SettlementSystem.NetMetering;

        public bool IsNetBilling => System == SettlementSystem.NetBilling;

        public TariffGroup Tariff
        {
            get => _settings.Tariff;
            set => SetSetting(_settings.Tariff, value, x => _settings.Tariff = x);
        }

        public bool HasTwoZones => Tariff != TariffGroup.G11;

        public bool IsG12 => Tariff == TariffGroup.G12;

        public bool ShowZoneBalancing => IsNetMetering && HasTwoZones;

        public int PeriodMonths
        {
            get => _settings.PeriodMonths;
            set => SetSetting(_settings.PeriodMonths, value, x => _settings.PeriodMonths = x);
        }

        public DateTime SettlementReading
        {
            get => _settings.SettlementReading;
            set => SetSetting(_settings.SettlementReading, value.Date, x => _settings.SettlementReading = x);
        }

        public ZoneBalancing ZoneBalancing
        {
            get => _settings.ZoneBalancing;
            set => SetSetting(_settings.ZoneBalancing, value, x => _settings.ZoneBalancing = x);
        }

        public DepositPrice DepositPrice
        {
            get => _settings.DepositPrice;
            set => SetSetting(_settings.DepositPrice, value, x => _settings.DepositPrice = x);
        }

        public int G12AfternoonStart
        {
            get => _settings.G12AfternoonStart;
            set => SetSetting(_settings.G12AfternoonStart, value, x => _settings.G12AfternoonStart = x);
        }

        public int G12NightStart
        {
            get => _settings.G12NightStart;
            set => SetSetting(_settings.G12NightStart, value, x => _settings.G12NightStart = x);
        }

        /// <summary>
        /// Net-metering coefficient from the main window (0,8 or 0,7).
        /// </summary>
        public double NetMeteringCoefficient
        {
            get => _netMeteringCoefficient;
            set
            {
                if (SetProperty(ref _netMeteringCoefficient, value))
                {
                    Recalculate();
                }
            }
        }

        /// <summary>
        /// Net-billing deposit coefficient from the net-billing tab.
        /// </summary>
        public double DepositCoefficient
        {
            get => _depositCoefficient;
            set
            {
                if (SetProperty(ref _depositCoefficient, value))
                {
                    Recalculate();
                }
            }
        }

        public BillingResult Result
        {
            get => _result;
            private set => SetProperty(ref _result, value);
        }

        /// <summary>
        /// Settlement periods, the newest first.
        /// </summary>
        public ObservableCollection<BillPeriodRow> Periods { get; } = [];

        public ObservableCollection<TariffPricesRow> Prices { get; } = [];

        public TariffPricesRow? SelectedPrices
        {
            get => _selectedPrices;
            set
            {
                if (SetProperty(ref _selectedPrices, value))
                {
                    RemovePricesCommand.NotifyCanExecuteChanged();
                }
            }
        }

        /// <summary>
        /// The period in progress, null when the data ends exactly at a reading.
        /// </summary>
        public BillPeriodRow? CurrentPeriod => Periods.FirstOrDefault(x => !x.Period.IsComplete);

        /// <summary>
        /// The newest settled period.
        /// </summary>
        public BillPeriodRow? LastSettledPeriod => Periods.FirstOrDefault(x => x.Period.IsComplete);

        // Texts of the summary strip.

        public string CurrentGrossText => CurrentPeriod is { } current ? $"{current.Period.Gross:N2}" : "–";

        public string CurrentSubText => CurrentPeriod is { } current
            ? $"za dane do {current.Period.DataTo.AddHours(-1):dd.MM.yyyy}"
            : "brak okresu w toku";

        public string SurplusLabel => IsNetMetering ? "NADWYŻKA DO WYKORZYSTANIA" : "DEPOZYT DO WYKORZYSTANIA";

        public string SurplusValueText => Periods.FirstOrDefault() is { } newest
            ? IsNetMetering ? $"{newest.Period.SurplusAfterKwh:N0}" : $"{newest.Period.DepositAfter:N2}"
            : "–";

        public string SurplusUnit => IsNetMetering ? " kWh" : " zł";

        public string ExpiringLabel => CurrentPeriod is { } current
            ? $"PRZEPADNIE PRZY ODCZYCIE {current.Period.End:dd.MM.yyyy}"
            : "PRZEPADŁO PRZY OSTATNIM ODCZYCIE";

        public string ExpiringValueText => Periods.FirstOrDefault() is { } newest
            ? IsNetMetering ? $"{newest.Period.ExpiredKwh:N0}" : $"{newest.Period.DepositExpired:N2}"
            : "–";

        public string LastSettledGrossText => LastSettledPeriod is { } last ? $"{last.Period.Gross:N2}" : "–";

        public string LastSettledSubText => LastSettledPeriod?.PeriodText ?? "brak rozliczonego okresu";

        /// <summary>
        /// Expected bill of the period in progress at its reading; null when no period is in progress.
        /// </summary>
        public BillForecast? Forecast
        {
            get => _forecast;
            private set => SetProperty(ref _forecast, value);
        }

        /// <summary>
        /// Running totals of the period in progress for the chart.
        /// </summary>
        public ForecastChart? Chart
        {
            get => _chart;
            private set => SetProperty(ref _chart, value);
        }

        public string ChartTitle => Forecast is { } forecast
            ? IsNetMetering
                ? $"OKRES W TOKU: POBRANA A OPUST DO WYKORZYSTANIA [kWh], PROGNOZA DO ODCZYTU {forecast.Actual.End:dd.MM.yyyy}"
                : $"OKRES W TOKU: KOSZT ENERGII A DEPOZYT [zł], PROGNOZA DO ODCZYTU {forecast.Actual.End:dd.MM.yyyy}"
            : "BRAK OKRESU W TOKU";

        public string ForecastLabel => Forecast is { } forecast
            ? $"PROGNOZA NA ODCZYT {forecast.Actual.End:dd.MM.yyyy}"
            : "PROGNOZA";

        public string ForecastValueText => Forecast is { } forecast ? $"≈ {forecast.MeanGross:N0}" : "–";

        public string ForecastSubText => Forecast switch
        {
            null => "brak okresu w toku",
            { IsApproximate: true } => "przybliżona: brak danych z poprzednich lat",
            { Scenarios.Count: 1 } => "na podstawie 1 roku wstecz",
            var forecast => $"{forecast.MinGross:N0} – {forecast.MaxGross:N0} zł, {forecast.Scenarios.Count} lata wstecz"
        };

        /// <summary>
        /// Tool tip: the bill of each scenario.
        /// </summary>
        public string ForecastDetails => Forecast is { } forecast
            ? "Brakujące godziny do odczytu wzięte z tych samych godzin w poprzednich latach, ceny z najnowszego cennika:\r\n" +
              string.Join("\r\n", forecast.Scenarios.Select(x =>
                  $"• {x.Label}: {x.Period.Gross:N2} zł brutto, do zapłaty {x.Period.ToPayKwh:N0} kWh" +
                  (IsNetMetering && x.Period.ExpiredKwh > 0.5 ? $", przepadnie {x.Period.ExpiredKwh:N0} kWh" : string.Empty)))
            : "Prognoza dotyczy okresu w toku; dane kończą się w dniu odczytu.";

        /// <summary>
        /// The settings in one sentence, for the report.
        /// </summary>
        public string SettingsDescription
        {
            get
            {
                var system = IsNetMetering
                    ? $"Opusty (współczynnik {NetMeteringCoefficient:0.00})"
                    : $"Net-billing (depozyt wg {(DepositPrice == DepositPrice.Rce ? "RCE" : "RCEm")}, współczynnik {DepositCoefficient:0.00})";
                return $"{system}, taryfa {Tariff}, okresy {PeriodMonths}-miesięczne od odczytu {SettlementReading:dd.MM.yyyy}.";
            }
        }

        /// <summary>
        /// The summary strip of the Bill tab, for the report.
        /// </summary>
        public IReadOnlyList<Model.Report.ReportReadout> ReportReadouts() =>
        [
            new(ForecastLabel, ForecastValueText == "–" ? "–" : $"{ForecastValueText} zł", ForecastSubText),
            new("BIEŻĄCY OKRES DO ZAPŁATY", CurrentGrossText == "–" ? "–" : $"{CurrentGrossText} zł", CurrentSubText),
            new(SurplusLabel, SurplusValueText == "–" ? "–" : $"{SurplusValueText}{SurplusUnit}", string.Empty),
            new("OSTATNI ROZLICZONY OKRES", LastSettledGrossText == "–" ? "–" : $"{LastSettledGrossText} zł", LastSettledSubText),
        ];

        public string Status
        {
            get => _status;
            private set => SetProperty(ref _status, value);
        }

        public IAsyncRelayCommand AddPricesCommand { get; }

        public IAsyncRelayCommand RemovePricesCommand { get; }

        /// <summary>
        /// Loads the stored settings and prices.
        /// </summary>
        public async Task LoadAsync()
        {
            try
            {
                _settings = await Task.Run(_store.GetSettingsAsync);
                var prices = await Task.Run(_store.GetPricesAsync);

                Prices.Clear();
                foreach (var price in prices)
                {
                    Prices.Add(new TariffPricesRow(price, OnPricesChangedAsync));
                }

                OnPropertyChanged(string.Empty);
                RemovePricesCommand.NotifyCanExecuteChanged();
                Recalculate();
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się odczytać ustawień rachunku.\r\n\r\n{e.Message}");
            }
        }

        /// <summary>
        /// Takes all imported records (the bills need the whole history) and the stored market prices.
        /// </summary>
        public async Task UpdateAsync(IReadOnlyList<ImportFileRecord> records)
        {
            _records = records.OrderBy(x => x.Date).ToList();

            var requestId = ++_updateRequestId;
            try
            {
                if (_records.Count > 0)
                {
                    var from = _records[0].Date.Date;
                    var to = _records[^1].Date.Date.AddDays(1);
                    var rce = await Task.Run(() => _marketPriceStore.GetRcePricesAsync(from, to));
                    var rcem = await Task.Run(_marketPriceStore.GetRcemPricesAsync);

                    if (requestId != _updateRequestId)
                    {
                        return;
                    }

                    _rceByHour = rce.ToDictionary(x => x.Hour, x => x.PricePlnMwh);
                    _rcemByMonth = rcem.ToDictionary(x => x.Month, x => x.PricePlnMwh);
                }

                Recalculate();
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się odczytać cen energii do rachunku.\r\n\r\n{e.Message}");
            }
        }

        /// <summary>
        /// Reads the stored market prices again, e.g. after RCE prices were downloaded.
        /// </summary>
        public Task RefreshMarketPricesAsync() => UpdateAsync(_records);

        private void SetSetting<T>(T current, T value, Action<T> set)
        {
            if (EqualityComparer<T>.Default.Equals(current, value))
            {
                return;
            }

            set(value);
            // Several visibility flags depend on the settings, so all bindings are refreshed.
            OnPropertyChanged(string.Empty);
            _ = SaveSettingsAsync();
            Recalculate();
        }

        private async Task SaveSettingsAsync()
        {
            try
            {
                var settings = _settings;
                await Task.Run(() => _store.SaveSettingsAsync(settings));
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się zapisać ustawień rachunku.\r\n\r\n{e.Message}");
            }
        }

        private async Task OnPricesChangedAsync(TariffPricesRow row)
        {
            try
            {
                var prices = row.Prices;
                prices.Id = await Task.Run(() => _store.SavePricesAsync(prices));
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się zapisać cennika.\r\n\r\n{e.Message}");
            }

            Recalculate();
        }

        private async Task AddPricesAsync()
        {
            // A copy of the newest prices from the first day of the next month, to change what has changed.
            var newest = Prices.OrderBy(x => x.ValidFrom).LastOrDefault()?.Prices ?? TariffPrices.Default2025();
            var copy = newest.Copy();
            copy.Id = 0;
            var nextMonth = DateTime.Today.AddMonths(1);
            copy.ValidFrom = new DateTime(nextMonth.Year, nextMonth.Month, 1);
            if (copy.ValidFrom <= newest.ValidFrom)
            {
                copy.ValidFrom = newest.ValidFrom.AddMonths(1);
            }

            var row = new TariffPricesRow(copy, OnPricesChangedAsync);
            Prices.Add(row);
            SelectedPrices = row;
            await OnPricesChangedAsync(row);
            RemovePricesCommand.NotifyCanExecuteChanged();
        }

        private async Task RemovePricesAsync()
        {
            if (SelectedPrices is not { } row || Prices.Count <= 1)
            {
                return;
            }

            if (!_userDialogs.Confirm($"Usunąć cennik obowiązujący od {row.ValidFrom:dd.MM.yyyy}?"))
            {
                return;
            }

            try
            {
                var id = row.Prices.Id;
                await Task.Run(() => _store.DeletePricesAsync(id));
                Prices.Remove(row);
                SelectedPrices = null;
                Recalculate();
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się usunąć cennika.\r\n\r\n{e.Message}");
            }
        }

        /// <summary>
        /// All imported records ordered by date.
        /// </summary>
        public IReadOnlyList<ImportFileRecord> Records => _records;

        /// <summary>
        /// Creates billing inputs for other records (e.g. simulated ones) with a copy of the current settings and prices,
        /// so it can be used off the UI thread.
        /// </summary>
        public Func<IReadOnlyList<ImportFileRecord>, BillingInput> CreateInputFactory()
        {
            var settings = _settings.Copy();
            var prices = Prices.Select(x => x.Prices.Copy()).ToList();
            var rce = _rceByHour;
            var rcem = _rcemByMonth;
            var netMeteringCoefficient = NetMeteringCoefficient;
            var depositCoefficient = DepositCoefficient;

            return records => CreateInput(records, settings, prices, rce, rcem, netMeteringCoefficient, depositCoefficient, out _);
        }

        /// <summary>
        /// Input for comparing the settlement systems, with a copy of the current settings and prices.
        /// </summary>
        /// <summary>
        /// All records and the billing input for them with the readings changed to the given day and period length,
        /// to calculate the bill for exactly the period of an invoice. A snapshot, safe to use off the UI thread.
        /// </summary>
        public (IReadOnlyList<ImportFileRecord> Records, Func<DateTime, int, BillingInput> InputFor) CreateInvoiceSnapshot()
        {
            var records = _records;
            var settings = _settings.Copy();
            var prices = Prices.Select(x => x.Prices.Copy()).ToList();
            var rce = _rceByHour;
            var rcem = _rcemByMonth;
            var netMeteringCoefficient = NetMeteringCoefficient;
            var depositCoefficient = DepositCoefficient;

            return (records, (reading, months) =>
            {
                var periodSettings = settings.Copy();
                periodSettings.SettlementReading = reading;
                periodSettings.PeriodMonths = months;
                return CreateInput(records, periodSettings, prices, rce, rcem, netMeteringCoefficient, depositCoefficient, out _);
            });
        }

        public ComparisonInput CreateComparisonInput(ComparisonWindow window, double dynamicMargin) => new()
        {
            Records = _records,
            Settings = _settings.Copy(),
            Prices = Prices.Select(x => x.Prices.Copy()).ToList(),
            NetMeteringCoefficient = NetMeteringCoefficient,
            DepositCoefficient = DepositCoefficient,
            RceByHour = _rceByHour,
            RcemByMonth = _rcemByMonth,
            DynamicMargin = dynamicMargin,
            Window = window
        };

        private static BillingInput CreateInput(
            IReadOnlyList<ImportFileRecord> records,
            BillingSettings settings,
            List<TariffPrices> prices,
            Dictionary<DateTime, double> rce,
            Dictionary<DateTime, double> rcem,
            double netMeteringCoefficient,
            double depositCoefficient,
            out double fedWithoutPriceKwh)
        {
            var depositByDay = new Dictionary<DateTime, double>();
            fedWithoutPriceKwh = 0.0;

            if (settings.System == SettlementSystem.NetBilling && records.Count > 0)
            {
                var useRce = settings.DepositPrice == DepositPrice.Rce;
                var deposit = NetBillingCalculator.Calculate(records, rce, rcem, Aggregation.Day, depositCoefficient);
                foreach (var day in deposit.Periods)
                {
                    depositByDay[day.Time] = useRce ? day.ValueRce : day.ValueRcem;
                    fedWithoutPriceKwh += useRce ? day.FedWithoutRceKwh : day.FedWithoutRcemKwh;
                }
            }

            return new BillingInput
            {
                Records = records,
                Settings = settings,
                NetMeteringCoefficient = netMeteringCoefficient,
                Prices = prices,
                DepositByDay = depositByDay
            };
        }

        private void Recalculate()
        {
            var input = CreateInput(_records, _settings, Prices.Select(x => x.Prices).ToList(), _rceByHour, _rcemByMonth,
                NetMeteringCoefficient, DepositCoefficient, out var fedWithoutPriceKwh);
            Result = BillingCalculator.Calculate(input);
            Forecast = BillForecaster.Forecast(input, Result);
            Chart = Forecast is null ? null : ForecastChart.Build(input, Result, Forecast);

            Periods.Clear();
            foreach (var period in Enumerable.Reverse(Result.Periods))
            {
                Periods.Add(new BillPeriodRow(period));
            }

            // The summary texts depend on the periods.
            OnPropertyChanged(string.Empty);
            UpdateStatus(fedWithoutPriceKwh);
            ResultUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void UpdateStatus(double fedWithoutPriceKwh)
        {
            var notes = new List<string>();

            if (_records.Count == 0)
            {
                notes.Add("Zaimportuj dane, żeby policzyć rachunki.");
            }

            if (Result.HasZeroEnergyPrice)
            {
                notes.Add("W cenniku brakuje ceny energii (0 zł) dla części godzin.");
            }

            if (Result.DataBeforeFirstPrices)
            {
                notes.Add("Dane zaczynają się przed pierwszym cennikiem; wcześniejsze godziny liczone są według pierwszego cennika.");
            }

            if (IsNetBilling && fedWithoutPriceKwh > 0.5)
            {
                var price = DepositPrice == DepositPrice.Rce ? "RCE (pobierz je w zakładce Net-billing dla całego okresu)" : "RCEm (wpisz je w zakładce Net-billing)";
                notes.Add($"{fedWithoutPriceKwh:N0} kWh energii oddanej nie ma ceny {price}, więc depozyt jest zaniżony.");
            }

            Status = string.Join(" ", notes);
        }
    }
}
