using CommunityToolkit.Mvvm.ComponentModel;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.Analysis;

namespace ProsumentEneaItmTool.UI
{
    public enum AnalysisChart
    {
        /// <summary>
        /// Energy of each month.
        /// </summary>
        Months,

        /// <summary>
        /// Energy of each hour of each day.
        /// </summary>
        HourMap
    }

    public enum MapValue
    {
        Taken,
        Fed,

        /// <summary>
        /// Fed minus taken.
        /// </summary>
        Balance
    }

    /// <summary>
    /// Charts of the selected date range.
    /// </summary>
    internal class AnalysisVM : ObservableObject
    {
        private List<ImportFileRecord> _records = [];
        private List<MonthEnergy> _months = [];
        private HourDayMap? _map;
        private AnalysisChart _chart = AnalysisChart.Months;
        private MapValue _mapValue = MapValue.Balance;
        private bool _showBeforeBalancing;

        /// <summary>
        /// Raised after the data or the way of showing it changes.
        /// </summary>
        public event EventHandler? ResultUpdated;

        public IReadOnlyList<MonthEnergy> Months => _months;

        /// <summary>
        /// Built when first needed, it is much bigger than the months.
        /// </summary>
        public HourDayMap Map => _map ??= HourDayMap.Build(_records, _showBeforeBalancing);

        public AnalysisChart Chart
        {
            get => _chart;
            set
            {
                if (SetProperty(ref _chart, value))
                {
                    OnPropertyChanged(nameof(IsHourMap));
                    OnPropertyChanged(nameof(Title));
                    OnPropertyChanged(nameof(Description));
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public bool IsHourMap => _chart == AnalysisChart.HourMap;

        public MapValue MapValue
        {
            get => _mapValue;
            set
            {
                if (SetProperty(ref _mapValue, value))
                {
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public bool ShowBeforeBalancing
        {
            get => _showBeforeBalancing;
            set
            {
                if (SetProperty(ref _showBeforeBalancing, value))
                {
                    _map = null;
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string Title => _chart == AnalysisChart.HourMap ? "ENERGIA W GODZINACH KAŻDEGO DNIA" : "ENERGIA W MIESIĄCACH";

        public string Description => _chart == AnalysisChart.HourMap
            ? "Każda kolumna to jeden dzień z zakresu dat wybranego po lewej, każdy wiersz to godzina doby. Bilans to wysłana minus pobrana: niebieski to nadwyżka oddana do sieci, czerwony to pobór. Skala kończy się na wartości, której nie przekracza 99% godzin, żeby pojedyncze skoki nie przygasiły reszty. Puste pola to godziny bez danych."
            : "Miesiące kalendarzowe z zakresu dat wybranego po lewej. Miesiąc bez pełnych danych (zakres zaczyna się albo kończy w jego trakcie, brakuje godzin) ma jaśniejsze słupki.";

        public string Summary
        {
            get
            {
                if (_months.Count == 0)
                {
                    return "Brak danych w wybranym zakresie.";
                }

                var incomplete = _months.Count(x => !x.IsComplete);
                var months = MonthsText(_months.Count);
                return incomplete == 0
                    ? $"{months}, wszystkie z pełnymi danymi."
                    : $"{months}, w tym niepełne: {incomplete}.";
            }
        }

        public void Update(List<ImportFileRecord> records)
        {
            _records = records;
            _months = MonthlyEnergy.Aggregate(records);
            _map = null;
            OnPropertyChanged(nameof(Months));
            OnPropertyChanged(nameof(Summary));
            ResultUpdated?.Invoke(this, EventArgs.Empty);
        }

        private static string MonthsText(int count)
        {
            var lastDigit = count % 10;
            var lastTwoDigits = count % 100;
            var word = count == 1
                ? "miesiąc"
                : lastDigit is >= 2 and <= 4 && lastTwoDigits is < 12 or > 14 ? "miesiące" : "miesięcy";
            return $"{count} {word}";
        }
    }
}
