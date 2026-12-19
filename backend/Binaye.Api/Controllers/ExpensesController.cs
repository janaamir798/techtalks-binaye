using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>Building expenses (API-07). Everyone in the building can read; only the treasurer can add.</summary>
[ApiController]
[Route("api/expenses")]
[Authorize]
public class ExpensesController(ExpenseService expenseService) : ControllerBase
{
    /// <summary>List one month's expenses and their total, e.g. ?period=2026-11.</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<ExpenseListResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] string? period) =>
        Ok(ApiResponse<ExpenseListResponse>.Ok(await expenseService.ListAsync(period)));

    /// <summary>Record an expense. Sent as a form (not JSON) because a form can also carry a receipt photo.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.Treasurer)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<ApiResponse<ExpenseDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromForm] CreateExpenseRequest request) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<ExpenseDto>.Ok(await expenseService.CreateAsync(request)));
}
