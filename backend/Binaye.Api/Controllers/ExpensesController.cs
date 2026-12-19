using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>Building expenses (API-07, API-08). Everyone in the building can read; only the treasurer can add.</summary>
[ApiController]
[Route("api/expenses")]
[Authorize]
public class ExpensesController(ExpenseService expenseService, LedgerService ledgerService) : ControllerBase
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
    [RequestSizeLimit(30 * 1024 * 1024)] // the 5 MB rule is checked in the service, with a clear message
    [ProducesResponseType<ApiResponse<ExpenseDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromForm] CreateExpenseRequest request) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse<ExpenseDto>.Ok(await expenseService.CreateAsync(request)));

    /// <summary>Download an expense's receipt photo (treasurer and residents of the same building).</summary>
    [HttpGet("{id:guid}/receipt")]
    public async Task<IActionResult> Receipt(Guid id)
    {
        var (content, contentType, downloadName) = await expenseService.OpenReceiptAsync(id);
        // "nosniff" + "attachment" (added by File(..., downloadName)) stop a browser from ever
        // running an uploaded file as a web page.
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(content, contentType, downloadName);
    }

    /// <summary>API-09: cancel an expense entered by mistake, together with its charges.</summary>
    [HttpPost("{id:guid}/reverse")]
    [Authorize(Roles = Roles.Treasurer)]
    [ProducesResponseType<ApiResponse<ReverseExpenseResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reverse(Guid id, ReverseRequest request) =>
        Ok(ApiResponse<ReverseExpenseResponse>.Ok(await ledgerService.ReverseExpenseAsync(id, request.Reason)));
}
