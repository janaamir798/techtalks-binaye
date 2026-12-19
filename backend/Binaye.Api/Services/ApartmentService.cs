using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Data;
using Binaye.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Binaye.Api.Services;

/// <summary>Apartments and their cost shares (PRD R1, TDD API-04, API-05).</summary>
public class ApartmentService(BinayeDbContext db, ICurrentUser currentUser)
{
    /// <summary>
    /// All apartments of the caller's building, in apartment-number order, with their percentage.
    /// No "where BuildingId = ..." is needed here: the DbContext's global filter adds it.
    /// </summary>
    public async Task<ApartmentListResponse> ListAsync()
    {
        var apartments = await db.Apartments.AsNoTracking().ToListAsync();
        int totalActiveUnits = apartments.Where(a => a.IsActive).Sum(a => a.ShareUnits);

        var items = apartments
            .OrderBy(a => a.Number, ApartmentNumberComparer.Instance)
            .Select(a => ToDto(a, totalActiveUnits))
            .ToList();
        return new ApartmentListResponse(totalActiveUnits, items);
    }

    /// <summary>Adds an apartment to the caller's building. Its number must be new in that building.</summary>
    public async Task<ApartmentDto> CreateAsync(CreateApartmentRequest request)
    {
        var buildingId = currentUser.BuildingId!.Value; // always from the token, never from the request
        var number = request.Number.Trim();

        // SQL Server compares text case-insensitively by default, so "a" counts as a duplicate of "A".
        if (await db.Apartments.AnyAsync(a => a.Number == number))
            throw DuplicateNumber(number);

        var apartment = new Apartment
        {
            BuildingId = buildingId,
            Number = number,
            ShareUnits = request.ShareUnits,
            OccupantType = request.OccupantType!.Value,
            IsActive = true
        };
        db.Apartments.Add(apartment);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("IX_Apartments_BuildingId_Number") == true)
        {
            // Two requests adding the same number at the same moment: the unique index catches the second.
            throw DuplicateNumber(number);
        }

        int totalActiveUnits = await db.Apartments.Where(a => a.IsActive).SumAsync(a => a.ShareUnits);
        return ToDto(apartment, totalActiveUnits);
    }

    /// <summary>
    /// Months already generated are not affected: their charges are stored as amounts in the ledger,
    /// and the units are only read again the next time dues are generated.
    /// </summary>
    public async Task<ApartmentDto> UpdateAsync(Guid id, UpdateApartmentRequest request)
    {
        var apartment = await db.Apartments.SingleOrDefaultAsync(a => a.Id == id)
            ?? throw ApiException.NotFound("Apartment not found.");
        apartment.ShareUnits = request.ShareUnits!.Value;
        apartment.OccupantType = request.OccupantType!.Value;
        apartment.IsActive = request.IsActive!.Value;
        await db.SaveChangesAsync();

        int totalActiveUnits = await db.Apartments.Where(a => a.IsActive).SumAsync(a => a.ShareUnits);
        return ToDto(apartment, totalActiveUnits);
    }

    private static ApartmentDto ToDto(Apartment a, int totalActiveUnits) => new(
        a.Id,
        a.Number,
        a.ShareUnits,
        SharePercent: a.IsActive && totalActiveUnits > 0
            ? Math.Round(100m * a.ShareUnits / totalActiveUnits, 2) // display only; money uses units
            : 0m,
        a.OccupantType,
        a.IsActive);

    private static ApiException DuplicateNumber(string number) =>
        new(StatusCodes.Status409Conflict, "DUPLICATE_APARTMENT_NUMBER",
            $"An apartment numbered \"{number}\" already exists in this building.");
}
