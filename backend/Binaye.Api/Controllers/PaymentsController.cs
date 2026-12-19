using Binaye.Api.Common;
using Binaye.Api.Contracts;
using Binaye.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Binaye.Api.Controllers;

/// <summary>Payments and their reversal (API-12, API-13). Treasurer only.</summary>
[ApiController]
[Authorize(Roles = Roles.Treasurer)]
public class PaymentsController(LedgerService ledgerService) : ControllerBase
{
    /// <summary>Record a full or partial payment. 201 = recorded, 200 = this form was already recorded before.</summary>
    [HttpPost("api/payments")]
    [ProducesResponseType<ApiResponse<PaymentResponse>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiResponse<PaymentResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Record(RecordPaymentRequest request)
    {
        var (payment, created) = await ledgerService.RecordPaymentAsync(request);
        return StatusCode(created ? StatusCodes.Status201Created : StatusCodes.Status200OK,
            ApiResponse<PaymentResponse>.Ok(payment));
    }

    /// <summary>Reverse a payment with a reason. The original stays visible in the statement.</summary>
    [HttpPost("api/ledger-entries/{id:guid}/reverse")]
    [ProducesResponseType<ApiResponse<ReversePaymentResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reverse(Guid id, ReverseRequest request) =>
        Ok(ApiResponse<ReversePaymentResponse>.Ok(await ledgerService.ReversePaymentAsync(id, request.Reason)));
}
