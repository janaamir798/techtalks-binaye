using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>Billing months (API-10, API-11). Treasurer only.</summary>
[ApiController]
[Route("api/periods")]
[Authorize(Roles = Roles.Treasurer)]
public class PeriodsController(DuesService duesService) : ControllerBase
{
    /// <summary>List the months with their status, expense total and closing date.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<IReadOnlyList<PeriodDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List() =>
        Ok(ApiResponse<IReadOnlyList<PeriodDto>>.Ok(await duesService.ListAsync()));

    /// <summary>Split the month's expenses between the apartments and close the month (only once).</summary>
    [HttpPost("{period}/generate-dues")]
    [ProducesResponseType<ApiResponse<GenerateDuesResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GenerateDues(string period) =>
        Ok(ApiResponse<GenerateDuesResponse>.Ok(await duesService.GenerateAsync(period)));
}
