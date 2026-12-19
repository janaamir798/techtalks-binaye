using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>Statements and the building summary (API-14, API-15).</summary>
[ApiController]
[Authorize]
public class StatementsController(StatementService statementService) : ControllerBase
{
    /// <summary>An apartment's statement: any apartment for the treasurer, only their own for a resident.</summary>
    [HttpGet("api/apartments/{id:guid}/statement")]
    [ProducesResponseType<ApiResponse<StatementResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Statement(Guid id) =>
        Ok(ApiResponse<StatementResponse>.Ok(await statementService.GetStatementAsync(id)));

    /// <summary>Spending by category and collected amount for ?period=yyyy-MM; balances for the treasurer only.</summary>
    [HttpGet("api/building/summary")]
    [ProducesResponseType<ApiResponse<BuildingSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary([FromQuery] string? period) =>
        Ok(ApiResponse<BuildingSummaryResponse>.Ok(await statementService.GetSummaryAsync(period)));
}
