using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ProsumentEneaItmTool.Model.Comparison;
using ProsumentEneaItmTool.Model.NetBilling;
using ProsumentEneaItmTool.UI.Utils;

namespace ProsumentEneaItmTool.UI
{
    /// <summary>
    /// One settlement system in the comparison table.
    /// </summary>
    public class SystemRow
    {
        public SystemRow(SystemResult result, double years, double? currentGross, bool isCheapest, double netMeteringCoefficient)
        {
            Result = result;
            YearlyGross = result.Gross / years;
            DifferencePerYear = currentGross is double current ? (result.Gross - current) / years : null;
            IsCheapest = isCheapest;

            (Name, ShortName, Description) = result.Option switch
            {
                SettlementOption.NetMetering => ($"Opusty (współczynnik {netMeteringCoefficient:0.00})", "Opusty",
                    "Energia wysłana × współczynnik pokrywa pobraną; nadwyżka ważna 365 dni przed odczytem."),
                SettlementOption.NetBillingRce => ("Net-billing, depozyt RCE", "NB RCE",
                    "Depozyt: wysłana × godzinowa cena RCE (× 1,23 od 1.02.2025); pobrana według cennika."),
                SettlementOption.NetBillingRcem => ("Net-billing, depozyt RCEm", "NB RCEm",
                    "Depozyt według miesięcznej ceny RCEm; pobrana według cennika."),
                _ => ("Net-billing + taryfa dynamiczna", "Dynamiczna",
                    "Pobrana po godzinowej cenie RCE + marża sprzedawcy, depozyt według RCE; dystrybucja według cennika.")
            };
        }

        public SystemResult Result { get; }

        public string Name { get; }

        public string ShortName { get; }

        public string Description { get; }

        public double YearlyGross { get; }

        /// <summary>
        /// Per year compared to the current system; negative is cheaper.
        /// </summary>
        public double? DifferencePerYear { get; }

        public bool IsCurrent => Result.IsCurrent;

        public bool IsCheapest { get; }

        public string StateText => (IsCurrent, IsCheapest) switch
        {
            (true, true) => "obecny, najtańszy",
            (true, false) => "obecny",
            (false, true) => "najtańszy",
            _ => string.Empty
        };

        public string MissingText => Result.MissingPriceShare > 0.005 ? $"{Result.MissingPriceShare:P0}" : string.Empty;

        public string ExpiredText => Result.Option == SettlementOption.NetMetering
            ? $"{Result.ExpiredKwh:N0} kWh"
            : $"{Result.DepositExpired:N2} zł";
    }

    /// <summary>
    /// Bills of the same data in the different settlement systems.
    /// </summary>
    internal class ComparisonVM : ObservableObject
    {
        private readonly BillingVM _billing;
        private readonly IRcePriceUpdater _rcePriceUpdater;
        private readonly IUserDialogs _userDialogs;

        private ComparisonWindow _window = ComparisonWindow.LastYear;
        private double _dynamicMargin = 0.08;
        private SystemComparison? _comparison;
        private string _downloadStatus = string.Empty;
        private bool _isDownloading;
        private int _requestId;

        public ComparisonVM(BillingVM billing, IRcePriceUpdater rcePriceUpdater, IUserDialogs userDialogs)
        {
            _billing = billing;
            _rcePriceUpdater = rcePriceUpdater;
            _userDialogs = userDialogs;

            DownloadRcePricesCommand = new AsyncRelayCommand(DownloadRcePricesAsync, () => !IsDownloading && _billing.Records.Count > 0);
            _billing.ResultUpdated += (_, _) =>
            {
                DownloadRcePricesCommand.NotifyCanExecuteChanged();
                _ = RecalculateAsync();
            };
        }

        public event EventHandler? ResultUpdated;

        public ComparisonWindow Window
        {
            get => _window;
            set
            {
                if (SetProperty(ref _window, value))
                {
                    _ = RecalculateAsync();
                }
            }
        }

        public double DynamicMargin
        {
            get => _dynamicMargin;
            set
            {
                // The binding shows the exception message as a validation error.
                if (double.IsNaN(value) || value is < -1 or > 2)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), "Marża musi być z zakresu od -1 do 2 zł/kWh.");
                }

                if (SetProperty(ref _dynamicMargin, value))
                {
                    _ = RecalculateAsync();
                }
            }
        }

        public SystemComparison? Comparison
        {
            get => _comparison;
            private set => SetProperty(ref _comparison, value);
        }

        public ObservableCollection<SystemRow> Systems { get; } = [];

        public bool IsDownloading
        {
            get => _isDownloading;
            private set
            {
                if (SetProperty(ref _isDownloading, value))
                {
                    DownloadRcePricesCommand.NotifyCanExecuteChanged();
                }
            }
        }

        public string DownloadStatus
        {
            get => _downloadStatus;
            private set => SetProperty(ref _downloadStatus, value);
        }

        public IAsyncRelayCommand DownloadRcePricesCommand { get; }

        public string RangeText => Comparison is { } c
            ? $"{c.From:dd.MM.yyyy} – {c.To.AddHours(-1):dd.MM.yyyy}, kwoty brutto przeliczone na rok"
            : "brak danych";

        /// <summary>
        /// One sentence with the result.
        /// </summary>
        public string Summary
        {
            get
            {
                var cheapest = Systems.FirstOrDefault(x => x.IsCheapest);
                var current = Systems.FirstOrDefault(x => x.IsCurrent);
                if (cheapest is null)
                {
                    return string.Empty;
                }

                if (current is null || ReferenceEquals(cheapest, current))
                {
                    return $"Najtańszy w tym zakresie: {cheapest.Name}, {cheapest.YearlyGross:N0} zł rocznie.";
                }

                return $"Najtańszy w tym zakresie: {cheapest.Name}, {cheapest.YearlyGross:N0} zł rocznie, " +
                       $"o {current.YearlyGross - cheapest.YearlyGross:N0} zł rocznie mniej niż obecny ({current.Name}).";
            }
        }

        public string Warning => Systems.Any(x => x.Result.MissingPriceShare > 0.005)
            ? "Część energii nie ma ceny rynkowej (kolumna „Brak cen”): depozyt i taryfa dynamiczna są tam niepełne, więc wynik net-billingu jest zawyżony. Pobierz ceny RCE, a ceny RCEm wpisz w zakładce Net-billing. PSE publikuje RCE od 14.06.2024."
            : string.Empty;

        public async Task RecalculateAsync()
        {
            var input = _billing.CreateComparisonInput(Window, DynamicMargin);
            var requestId = ++_requestId;

            try
            {
                var comparison = await Task.Run(() => SystemComparer.Compare(input));
                if (requestId != _requestId)
                {
                    return;
                }

                Apply(comparison, input.NetMeteringCoefficient);
            }
            catch (Exception e)
            {
                _userDialogs.ShowError($"Nie udało się porównać systemów rozliczeń.\r\n\r\n{e.Message}");
            }
        }

        private void Apply(SystemComparison? comparison, double netMeteringCoefficient)
        {
            Comparison = comparison;
            Systems.Clear();

            if (comparison is not null)
            {
                var current = comparison.Systems.FirstOrDefault(x => x.IsCurrent)?.Gross;
                var cheapest = comparison.Systems.MinBy(x => x.Gross);
                foreach (var system in comparison.Systems)
                {
                    Systems.Add(new SystemRow(system, comparison.Years, current, ReferenceEquals(system, cheapest), netMeteringCoefficient));
                }
            }

            // The summary texts depend on the rows.
            OnPropertyChanged(string.Empty);
            ResultUpdated?.Invoke(this, EventArgs.Empty);
        }

        private async Task DownloadRcePricesAsync()
        {
            var records = _billing.Records;
            if (records.Count == 0)
            {
                return;
            }

            IsDownloading = true;
            try
            {
                var from = records[0].Date.Date < PseRceClient.FirstAvailableDay ? PseRceClient.FirstAvailableDay : records[0].Date.Date;
                var to = records[^1].Date.Date;
                var progress = new Progress<string>(x => DownloadStatus = x);

                var days = await Task.Run(() => _rcePriceUpdater.DownloadMissingAsync(from, to, progress, CancellationToken.None));
                DownloadStatus = days > 0 ? $"Pobrano ceny RCE dla {days} dni." : "Wszystkie dostępne ceny RCE są już pobrane.";

                await _billing.RefreshMarketPricesAsync();
            }
            catch (Exception e)
            {
                DownloadStatus = string.Empty;
                _userDialogs.ShowError($"Nie udało się pobrać cen RCE z PSE.\r\n\r\n{e.Message}");
            }
            finally
            {
                IsDownloading = false;
            }
        }
    }
}
