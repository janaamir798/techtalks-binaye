using Binaye.Api.Domain;

namespace Binaye.Api.Contracts;

/// <summary>One month in GET /api/periods (API-10). TotalCents counts active expenses only.</summary>
public record PeriodDto(string Period, PeriodStatus Status, long TotalCents, DateTime? ClosedAt);

public record ApartmentAmount(string ApartmentNumber, long AmountCents);

/// <summary>Result of generating dues (API-11): what each apartment was charged in total.</summary>
public record GenerateDuesResponse(string Period, long TotalCents, IReadOnlyList<ApartmentAmount> Charges);
