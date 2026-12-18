namespace Binaye.Api.Domain;

/// <summary>A unit that pays a share of the building's expenses (TDD §4.3).</summary>
public class Apartment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BuildingId { get; set; }

    /// <summary>Label such as "A" or "3B"; unique within the building.</summary>
    public string Number { get; set; } = "";

    /// <summary>Whole-number weight used to split expenses (1–100). Percentages are only displayed.</summary>
    public int ShareUnits { get; set; }

    public OccupantType OccupantType { get; set; }

    /// <summary>Inactive apartments receive no new charges. Apartments are never deleted.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
