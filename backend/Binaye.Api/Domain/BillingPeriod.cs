namespace Binaye.Api.Domain;

/// <summary>
/// One month of a building (TDD §4.5). Created Open when the first expense of that month
/// is recorded; becomes Closed (once, forever) when dues are generated.
/// </summary>
public class BillingPeriod
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BuildingId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public PeriodStatus Status { get; set; } = PeriodStatus.Open;
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedByUserId { get; set; }

    /// <summary>
    /// Concurrency token: SQL Server changes this value on every update. If two requests try
    /// to close the same period at the same time, EF Core sees that the row changed under it
    /// and the second save fails instead of charging the month twice.
    /// </summary>
    public byte[] RowVersion { get; set; } = null!;
}
