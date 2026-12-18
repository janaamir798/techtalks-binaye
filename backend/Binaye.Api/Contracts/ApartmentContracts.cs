using System.ComponentModel.DataAnnotations;
using Binaye.Api.Domain;

namespace Binaye.Api.Contracts;

/// <summary>Body of POST /api/apartments (API-04).</summary>
public class CreateApartmentRequest
{
    /// <summary>Label such as "A" or "3B", unique within the building.</summary>
    [Required, StringLength(10, MinimumLength = 1)]
    public string Number { get; set; } = "";

    /// <summary>Whole-number weight used to split expenses (e.g. 2 for a large apartment, 1 for a small one).</summary>
    [Range(1, 100, ErrorMessage = "Share units must be a whole number from 1 to 100.")]
    public int ShareUnits { get; set; }

    /// <summary>"Owner" or "Tenant".</summary>
    [Required]
    public OccupantType? OccupantType { get; set; }
}

/// <summary>
/// An apartment as shown to the treasurer. SharePercent is only for display: it is this
/// apartment's units divided by the units of all ACTIVE apartments (inactive ones show 0%).
/// </summary>
public record ApartmentDto(
    Guid Id,
    string Number,
    int ShareUnits,
    decimal SharePercent,
    OccupantType OccupantType,
    bool IsActive);

/// <summary>The apartment list plus the total of active share units (the "100%").</summary>
public record ApartmentListResponse(int TotalActiveShareUnits, IReadOnlyList<ApartmentDto> Apartments);
