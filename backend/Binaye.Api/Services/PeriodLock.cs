using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>
/// Makes the operations that touch one month take turns: adding an expense, reversing an expense
/// and generating dues. Each one calls this first, inside its transaction.
/// </summary>
public class PeriodLock(BinayeDbContext db)
{
    /// <summary>
    /// The UPDATE sets Status to the value it already has, so nothing visible changes, but SQL Server
    /// keeps the row locked until the transaction ends. A second request waits here, and then reads
    /// the status the first one left behind.
    /// </summary>
    public async Task<PeriodStatus> AcquireAsync(Guid periodId)
    {
        await db.BillingPeriods.Where(p => p.Id == periodId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.Status, p => p.Status));
        return await db.BillingPeriods.Where(p => p.Id == periodId).Select(p => p.Status).SingleAsync();
    }
}
