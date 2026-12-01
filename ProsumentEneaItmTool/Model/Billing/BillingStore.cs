using Microsoft.EntityFrameworkCore;
using ProsumentEneaItmTool.Domain;
using ProsumentEneaItmTool.Model.DataBase;

namespace ProsumentEneaItmTool.Model.Billing
{
    internal interface IBillingStore
    {
        /// <summary>
        /// Stored settings, or the defaults when nothing is stored yet.
        /// </summary>
        Task<BillingSettings> GetSettingsAsync();

        Task SaveSettingsAsync(BillingSettings settings);

        /// <summary>
        /// Stored price sets ordered by the start date. On the first use the starting prices are stored.
        /// </summary>
        Task<List<TariffPrices>> GetPricesAsync();

        /// <summary>
        /// Adds a new price set (Id 0) or updates a stored one. Returns the stored Id.
        /// </summary>
        Task<int> SavePricesAsync(TariffPrices prices);

        Task DeletePricesAsync(int id);
    }

    internal class BillingStore : IBillingStore
    {
        private readonly IDbContextFactory<DataContext> _dataContextFactory;

        public BillingStore(IDbContextFactory<DataContext> dataContextFactory)
        {
            _dataContextFactory = dataContextFactory;
        }

        public async Task<BillingSettings> GetSettingsAsync()
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            return await dataContext.BillingSettings.AsNoTracking().FirstOrDefaultAsync() ?? new BillingSettings();
        }

        public async Task SaveSettingsAsync(BillingSettings settings)
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            var stored = await dataContext.BillingSettings.FirstOrDefaultAsync();
            if (stored is null)
            {
                dataContext.BillingSettings.Add(Copy(settings, new BillingSettings()));
            }
            else
            {
                Copy(settings, stored);
            }

            await dataContext.SaveChangesAsync();
        }

        public async Task<List<TariffPrices>> GetPricesAsync()
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            if (!await dataContext.TariffPrices.AnyAsync())
            {
                dataContext.TariffPrices.Add(TariffPrices.Default2025());
                await dataContext.SaveChangesAsync();
            }

            return await dataContext.TariffPrices.AsNoTracking().OrderBy(x => x.ValidFrom).ToListAsync();
        }

        public async Task<int> SavePricesAsync(TariffPrices prices)
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            var copy = prices.Copy();
            if (copy.Id == 0)
            {
                dataContext.TariffPrices.Add(copy);
            }
            else
            {
                dataContext.TariffPrices.Update(copy);
            }

            await dataContext.SaveChangesAsync();
            return copy.Id;
        }

        public async Task DeletePricesAsync(int id)
        {
            await using var dataContext = await _dataContextFactory.CreateDbContextAsync();

            await dataContext.TariffPrices.Where(x => x.Id == id).ExecuteDeleteAsync();
        }

        private static BillingSettings Copy(BillingSettings from, BillingSettings to)
        {
            to.System = from.System;
            to.Tariff = from.Tariff;
            to.PeriodMonths = from.PeriodMonths;
            to.SettlementReading = from.SettlementReading;
            to.ZoneBalancing = from.ZoneBalancing;
            to.DepositPrice = from.DepositPrice;
            to.G12AfternoonStart = from.G12AfternoonStart;
            to.G12NightStart = from.G12NightStart;
            return to;
        }
    }
}
