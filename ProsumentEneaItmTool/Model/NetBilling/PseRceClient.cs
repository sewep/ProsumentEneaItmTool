using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using ProsumentEneaItmTool.Domain;

namespace ProsumentEneaItmTool.Model.NetBilling
{
    internal interface IRcePriceSource
    {
        /// <summary>
        /// Hourly RCE prices for the given business days (inclusive). Days not published yet are missing.
        /// </summary>
        Task<List<RcePrice>> GetHourlyPricesAsync(DateTime dayFrom, DateTime dayTo, IProgress<int>? quartersLoaded, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Reads RCE prices from the public PSE API (report rce-pln).
    /// </summary>
    internal class PseRceClient : IRcePriceSource
    {
        /// <summary>
        /// The first business day available in the rce-pln report.
        /// </summary>
        public static readonly DateTime FirstAvailableDay = new(2024, 6, 14);

        private const string BaseUrl = "https://api.raporty.pse.pl/api/rce-pln";

        /// <summary>
        /// Waits before the next attempts after a temporary failure: a long download makes hundreds of requests
        /// and a single timeout or "too many requests" should not stop it.
        /// </summary>
        private static readonly TimeSpan[] _retryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];

        private readonly HttpClient _httpClient;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;

        public PseRceClient(HttpClient httpClient)
            : this(httpClient, Task.Delay)
        {
        }

        internal PseRceClient(HttpClient httpClient, Func<TimeSpan, CancellationToken, Task> delay)
        {
            _httpClient = httpClient;
            _delay = delay;
        }

        public async Task<List<RcePrice>> GetHourlyPricesAsync(DateTime dayFrom, DateTime dayTo, IProgress<int>? quartersLoaded, CancellationToken cancellationToken)
        {
            var filter = $"business_date ge '{dayFrom:yyyy-MM-dd}' and business_date le '{dayTo:yyyy-MM-dd}'";
            string? url = $"{BaseUrl}?$filter={Uri.EscapeDataString(filter)}&$select=business_date,period,rce_pln";

            var quarters = new List<QuarterPrice>();

            // The API returns 100 records per page and a link to the next one.
            while (url is not null)
            {
                var json = await GetWithRetryAsync(url, cancellationToken);
                var page = ParsePage(json);
                quarters.AddRange(page.Quarters);
                quartersLoaded?.Report(quarters.Count);
                url = page.NextLink;
            }

            return AggregateToHours(quarters);
        }

        private async Task<string> GetWithRetryAsync(string url, CancellationToken cancellationToken)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await _httpClient.GetStringAsync(url, cancellationToken);
                }
                catch (Exception e) when (attempt < _retryDelays.Length && IsTemporary(e, cancellationToken))
                {
                    await _delay(_retryDelays[attempt], cancellationToken);
                }
            }
        }

        /// <summary>
        /// No connection, timeout, too many requests or a server error; not a wrong request or a cancellation by the user.
        /// </summary>
        private static bool IsTemporary(Exception e, CancellationToken cancellationToken) => e switch
        {
            TaskCanceledException => !cancellationToken.IsCancellationRequested,
            HttpRequestException { StatusCode: null } => true,
            HttpRequestException { StatusCode: var code } => code is System.Net.HttpStatusCode.RequestTimeout
                or System.Net.HttpStatusCode.TooManyRequests
                || (int)code >= 500,
            _ => false
        };

        internal record QuarterPrice(DateTime BusinessDate, string Period, double PricePlnMwh);

        internal record Page(List<QuarterPrice> Quarters, string? NextLink);

        internal static Page ParsePage(string json)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var quarters = new List<QuarterPrice>();
            foreach (var item in root.GetProperty("value").EnumerateArray())
            {
                quarters.Add(new QuarterPrice(
                    DateTime.ParseExact(item.GetProperty("business_date").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    item.GetProperty("period").GetString()!,
                    item.GetProperty("rce_pln").GetDouble()));
            }

            var nextLink = root.TryGetProperty("nextLink", out var next) && next.ValueKind == JsonValueKind.String
                ? next.GetString()
                : null;

            return new Page(quarters, nextLink);
        }

        /// <summary>
        /// The hourly price is the average of the quarter-hour prices in that local hour.
        /// Before October 2025 PSE published hourly prices, which the report repeats for all four quarters.
        /// </summary>
        internal static List<RcePrice> AggregateToHours(IEnumerable<QuarterPrice> quarters)
        {
            return quarters
                .GroupBy(x => x.BusinessDate.AddHours(PeriodStartHour(x.Period)))
                .Select(x => new RcePrice { Hour = x.Key, PricePlnMwh = x.Average(q => q.PricePlnMwh) })
                .OrderBy(x => x.Hour)
                .ToList();
        }

        /// <summary>
        /// "13:45 - 14:00" -> 13.
        /// </summary>
        private static int PeriodStartHour(string period)
        {
            return int.Parse(period.AsSpan(0, 2), CultureInfo.InvariantCulture);
        }
    }
}
