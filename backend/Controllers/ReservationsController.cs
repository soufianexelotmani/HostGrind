using System.Text.Json;
using FluentValidation;
using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Security;
using HostGrid.Api.Services;
using HostGrid.Api.Validators;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HostGrid.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/organizations/{organizationId:guid}/reservations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ReservationsController(ReservationManagement reservations, ReservationLifecycle lifecycle,
    PaymentManagement payments, CancellationManagement cancellations, RefundManagement refunds,
    FinancialEvidence evidence) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpGet]
    public Task<Page<ReservationSummary>> List([FromQuery] ReservationFilter filter, CancellationToken token)
        => reservations.ListAsync(filter, token);

    [HttpGet("{id:guid}")]
    public Task<ReservationView> Get(Guid id, CancellationToken token) => reservations.GetAsync(id, token);

    [HttpPost]
    public async Task<IActionResult> Create(ReservationWrite input, CancellationToken token)
        => StatusCode(201, new { id = await reservations.CreateAsync(input, token) });

    [HttpPut("{id:guid}")]
    public Task Update(Guid id, ReservationWrite input, CancellationToken token) => reservations.UpdateAsync(id, input, token);

    [HttpPost("{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, ConfirmReservation input, CancellationToken token)
    {
        await lifecycle.ConfirmAsync(id, input, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/expire")]
    public async Task<IActionResult> Expire(Guid id, ExpireReservation input, CancellationToken token)
    {
        await lifecycle.ExpireAsync(id, input, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/check-in")]
    public async Task<IActionResult> CheckIn(Guid id, RecordStayEvent input, CancellationToken token)
    {
        await lifecycle.CheckInAsync(id, input, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/check-out")]
    public async Task<IActionResult> CheckOut(Guid id, RecordStayEvent input, CancellationToken token)
    {
        await lifecycle.CheckOutAsync(id, input, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/early-checkout")]
    public async Task<IActionResult> EarlyCheckout(Guid id, EarlyDeparture input, CancellationToken token)
    {
        await lifecycle.EarlyCheckoutAsync(id, input, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/release")]
    public async Task<IActionResult> Release(Guid id, ReleaseReservationNights input, CancellationToken token)
    {
        await lifecycle.ReleaseAsync(id, input, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/no-show")]
    public async Task<IActionResult> NoShow(Guid id, DeclareNoShow input, CancellationToken token)
    {
        await lifecycle.NoShowAsync(id, input, token);
        return NoContent();
    }

    [HttpGet("{id:guid}/lifecycle")]
    public Task<ReservationLifecycleView> Lifecycle(Guid id, CancellationToken token) => lifecycle.GetAsync(id, token);

    [HttpGet("{id:guid}/lifecycle/history")]
    public Task<Page<ReservationLifecycleEvent>> LifecycleHistory(Guid id, CancellationToken token, int page = 1, int size = 10)
        => lifecycle.HistoryAsync(id, page, size, token);

    [HttpPost("{id:guid}/extension-preview")]
    public Task<IReadOnlyList<AcceptedNight>> ExtensionPreview(Guid id, StayExtensionPreview input, CancellationToken token)
        => lifecycle.PreviewExtensionAsync(id, input, token);

    [HttpPost("{id:guid}/extend")]
    public async Task<IActionResult> Extend(Guid id, ExtendReservation input, CancellationToken token)
    {
        await lifecycle.ExtendAsync(id, input, token);
        return NoContent();
    }

    /// <summary>Manager-private payment history. Owners must use the minimized GET .../owner/reservations/{id}/payments projection.</summary>
    [HttpGet("{id:guid}/payments")]
    [Authorize(Policy = SecurityPolicies.TenantManager)]
    public Task<IReadOnlyList<PaymentView>> Payments(Guid id, [FromQuery] int page = 1, [FromQuery] int size = 20, CancellationToken token = default)
        => payments.ListAsync(id, page, size, token);

    [HttpPost("{id:guid}/payments")]
    public async Task<IActionResult> CreatePayment(Guid id, PaymentWrite input, CancellationToken token)
        => StatusCode(201, await payments.CreateAsync(id, input, token));

    [HttpPost("{id:guid}/payments/{paymentId:guid}/reverse")]
    public async Task<IActionResult> ReversePayment(Guid id, Guid paymentId, PaymentReversalWrite input, CancellationToken token)
    {
        await payments.ReverseAsync(id, paymentId, input.Reason, token);
        return NoContent();
    }

    [HttpPost("{id:guid}/payments/{paymentId:guid}/correct")]
    public async Task<IActionResult> CorrectPayment(Guid id, Guid paymentId, PaymentCorrectionWrite input, CancellationToken token)
        => StatusCode(201, await payments.CorrectAsync(id, paymentId, input.Replacement, input.Reason, token));

    [HttpGet("{id:guid}/financial-summary")]
    public Task<FinancialSummaryView> FinancialSummary(Guid id, CancellationToken token)
        => payments.SummaryAsync(id, token);

    [HttpPost("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationWrite input, CancellationToken token)
        => StatusCode(200, await cancellations.CancelAsync(id, input, token));

    [HttpGet("{id:guid}/cancellation")]
    public async Task<IActionResult> Cancellation(Guid id, CancellationToken token)
    {
        var result = await cancellations.GetAsync(id, token);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Manager-private refund history. Owners must use the minimized GET .../owner/reservations/{id}/refunds projection.</summary>
    [HttpGet("{id:guid}/refunds")]
    [Authorize(Policy = SecurityPolicies.TenantManager)]
    public Task<IReadOnlyList<RefundView>> Refunds(Guid id, [FromQuery] int page = 1, [FromQuery] int size = 20, CancellationToken token = default)
        => refunds.ListAsync(id, page, size, token);

    [HttpPost("{id:guid}/refunds")]
    public async Task<IActionResult> CreateRefund(Guid id, RefundWrite input, CancellationToken token)
        => StatusCode(201, await refunds.CreateAsync(id, input, token));

    [HttpPost("{id:guid}/payments/{paymentId:guid}/evidence")]
    [ServiceFilter(typeof(PropertyUploadLimit))]
    public async Task<IActionResult> AttachPaymentEvidence(Guid id, Guid paymentId, IFormFile? file,
        CancellationToken token)
        => StatusCode(201, await evidence.AttachPaymentAsync(id, paymentId, file, token));

    [HttpGet("{id:guid}/payments/{paymentId:guid}/evidence")]
    public async Task<IActionResult> PaymentEvidence(Guid id, Guid paymentId, CancellationToken token)
    {
        var data = await evidence.PaymentAsync(id, paymentId, token);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(data.Content, "application/pdf", data.Name, enableRangeProcessing: true);
    }

    [HttpPost("{id:guid}/refunds/{refundId:guid}/evidence")]
    [ServiceFilter(typeof(PropertyUploadLimit))]
    public async Task<IActionResult> AttachRefundEvidence(Guid id, Guid refundId, IFormFile? file,
        CancellationToken token)
        => StatusCode(201, await evidence.AttachRefundAsync(id, refundId, file, token));

    [HttpGet("{id:guid}/refunds/{refundId:guid}/evidence")]
    public async Task<IActionResult> RefundEvidence(Guid id, Guid refundId, CancellationToken token)
    {
        var data = await evidence.RefundAsync(id, refundId, token);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(data.Content, "application/pdf", data.Name, enableRangeProcessing: true);
    }

    [HttpPost("pricing-preview")]
    public Task<IReadOnlyList<AcceptedNight>> Preview(ReservationPreview input, CancellationToken token)
        => reservations.PreviewAsync(input, token);

    [HttpGet("{id:guid}/history")]
    public Task<Page<PriceRevisionView>> History(Guid id, CancellationToken token, int page = 1, int size = 10)
        => reservations.HistoryAsync(id, page, size, token);

    [HttpPost("historical")]
    [ServiceFilter(typeof(PropertyUploadLimit))]
    public async Task<IActionResult> Historical([FromForm] string request, IFormFile? file,
        [FromServices] IValidator<ReservationWrite> validator, CancellationToken token)
    {
        HistoricalReservation? input;
        try { input = JsonSerializer.Deserialize<HistoricalReservation>(request, Json); }
        catch (JsonException) { return Problem("Invalid historical reservation request.", statusCode: 400); }
        if (input?.Booking is null) return Problem("The historical reservation data is required.", statusCode: 400);
        var validation = await validator.ValidateAsync(input.Booking, token);
        if (!validation.IsValid) return BadRequest(new ValidationProblemDetails(validation.ToDictionary()));
        return StatusCode(201, new { id = await reservations.HistoricalAsync(input, file, token) });
    }

    [HttpGet("{id:guid}/evidence")]
    public async Task<IActionResult> Evidence(Guid id, CancellationToken token)
    {
        var file = await reservations.EvidenceAsync(id, token);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(file.Content, "application/pdf", file.Name, enableRangeProcessing: true);
    }
}
