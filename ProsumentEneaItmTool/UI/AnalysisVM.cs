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
        HourMap,

        /// <summary>
        /// Average of each hour of the day.
        /// </summary>
        Profile,

        /// <summary>
        /// The same months of different years.
        /// </summary>
        YearOverYear
    }

    public enum EnergyValue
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
        private List<ProfileHour>? _profile;
        private List<YearMonths>? _years;
        private ProfileDays _profileDays = ProfileDays.All;
        private AnalysisChart _chart = AnalysisChart.Months;
        private EnergyValue _energyValue = EnergyValue.Balance;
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

        public IReadOnlyList<YearMonths> Years => _years ??= YearOverYear.Build(_months);

        public IReadOnlyList<ProfileHour> Profile => _profile ??= DailyProfile.Build(Map, _profileDays);

        public ProfileDays ProfileDays
        {
            get => _profileDays;
            set
            {
                if (SetProperty(ref _profileDays, value))
                {
                    _profile = null;
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public AnalysisChart Chart
        {
            get => _chart;
            set
            {
                if (SetProperty(ref _chart, value))
                {
                    OnPropertyChanged(nameof(IsHourMap));
                    OnPropertyChanged(nameof(IsProfile));
                    OnPropertyChanged(nameof(HasEnergyValue));
                    OnPropertyChanged(nameof(Title));
                    OnPropertyChanged(nameof(Description));
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public bool IsHourMap => _chart == AnalysisChart.HourMap;

        public bool IsProfile => _chart == AnalysisChart.Profile;

        /// <summary>
        /// The chart can show balance, taken or fed energy.
        /// </summary>
        public bool HasEnergyValue => _chart is AnalysisChart.HourMap or AnalysisChart.YearOverYear;

        public EnergyValue EnergyValue
        {
            get => _energyValue;
            set
            {
                if (SetProperty(ref _energyValue, value))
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
                    _profile = null;
                    ResultUpdated?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string Title => _chart switch
        {
            AnalysisChart.HourMap => "ENERGIA W GODZINACH KAŻDEGO DNIA",
            AnalysisChart.Profile => "PROFIL DOBY: ŚREDNIA Z GODZIN",
            AnalysisChart.YearOverYear => "ROK DO ROKU: TE SAME MIESIĄCE W KOLEJNYCH LATACH",
            _ => "ENERGIA W MIESIĄCACH"
        };

        public string Description => _chart switch
        {
            AnalysisChart.YearOverYear => "Każda linia to jeden rok z zakresu dat wybranego po lewej (najnowszy najjaśniejszy). Pokazane są tylko miesiące z pełnymi danymi: część miesiąca wyglądałaby jak spadek. Żeby porównać wszystkie lata, wybierz Cały okres.",
            AnalysisChart.Profile => "Średnia energia w każdej godzinie doby z dni zakresu wybranego po lewej (dni bez danych w danej godzinie są pomijane). Dni wolne to soboty, niedziele i święta ustawowe. Godziny jak w danych Enea. Żeby porównać lato z zimą, zawęź zakres dat.",
            AnalysisChart.HourMap => "Każda kolumna to jeden dzień z zakresu dat wybranego po lewej, każdy wiersz to godzina doby. Bilans to wysłana minus pobrana: niebieski to nadwyżka oddana do sieci, czerwony to pobór. Skala kończy się na wartości, której nie przekracza 99% godzin, żeby pojedyncze skoki nie przygasiły reszty. Puste pola to godziny bez danych.",
            _ => "Miesiące kalendarzowe z zakresu dat wybranego po lewej. Miesiąc bez pełnych danych (zakres zaczyna się albo kończy w jego trakcie, brakuje godzin) ma jaśniejsze słupki."
        };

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
            _profile = null;
            _years = null;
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
