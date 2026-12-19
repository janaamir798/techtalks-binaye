using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>
/// Apartments of the treasurer's building (API-04). The [Authorize(Roles = ...)] attribute is the
/// role check: a resident's token gets 403 before any of this code runs (BR-01).
/// </summary>
[ApiController]
[Route("api/apartments")]
[Authorize(Roles = Roles.Treasurer)]
public class ApartmentsController(ApartmentService apartmentService, InvitationService invitationService) : ControllerBase
{
    /// <summary>API-06: create a single-use invitation link (valid 7 days) for a resident of this apartment.</summary>
    [HttpPost("{id:guid}/invitations")]
    [ProducesResponseType<ApiResponse<InvitationDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateInvitation(Guid id) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<InvitationDto>.Ok(await invitationService.CreateAsync(id)));

    /// <summary>API-05: change share units, occupant type or active status. Affects only months not generated yet.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiResponse<ApartmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, UpdateApartmentRequest request) =>
        Ok(ApiResponse<ApartmentDto>.Ok(await apartmentService.UpdateAsync(id, request)));

    /// <summary>List the building's apartments with their share percentages.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<ApartmentListResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List() =>
        Ok(ApiResponse<ApartmentListResponse>.Ok(await apartmentService.ListAsync()));

    /// <summary>Add an apartment (number unique in the building, 1–100 share units).</summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<ApartmentDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateApartmentRequest request) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<ApartmentDto>.Ok(await apartmentService.CreateAsync(request)));
}
