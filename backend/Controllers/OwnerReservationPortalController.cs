using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Enums;
using HostGrid.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HostGrid.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/organizations/{organizationId:guid}/owner/reservations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OwnerReservationPortalController(OwnerReservationPortalService portal) : ControllerBase
{
    /// <summary>Server-paged, read-only Owner reservation listing. Owner and tenant scope are server-enforced.</summary>
    [HttpGet]
    public Task<Page<OwnerReservationSummary>> List(
        [FromQuery] Guid? property,
        [FromQuery] BookingSource? source,
        [FromQuery] ReservationStatus? status,
        [FromQuery] PaymentStatus? paymentStatus,
        [FromQuery] DateOnly? arrivalFrom,
        [FromQuery] DateOnly? arrivalTo,
        [FromQuery] DateOnly? departureFrom,
        [FromQuery] DateOnly? departureTo,
        [FromQuery] string? reference,
        [FromQuery] string? sort,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20,
        CancellationToken token = default)
        => portal.ListAsync(new(property, source, status, paymentStatus, arrivalFrom, arrivalTo, departureFrom, departureTo,
            reference, sort, page, size), token);

    /// <summary>Read-only Owner reservation detail with authoritative financial summary.</summary>
    [HttpGet("{id:guid}")]
    public Task<OwnerReservationDetail> Get(Guid id, CancellationToken token) => portal.GetAsync(id, token);

    /// <summary>Read-only Owner cancellation outcome projection.</summary>
    [HttpGet("{id:guid}/cancellation")]
    public async Task<IActionResult> Cancellation(Guid id, CancellationToken token)
    {
        var result = await portal.CancellationAsync(id, token);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Reuses the authoritative financial summary; no Owner-specific calculation.</summary>
    [HttpGet("{id:guid}/financial-summary")]
    public Task<FinancialSummaryView> FinancialSummary(Guid id, CancellationToken token)
        => portal.FinancialSummaryAsync(id, token);

    /// <summary>Minimal Owner payment history projection.</summary>
    [HttpGet("{id:guid}/payments")]
    public Task<Page<OwnerPaymentView>> Payments(Guid id, int page = 1, int size = 20, CancellationToken token = default)
        => portal.PaymentsAsync(id, page, size, token);

    /// <summary>Minimal Owner refund history projection.</summary>
    [HttpGet("{id:guid}/refunds")]
    public Task<Page<OwnerRefundView>> Refunds(Guid id, int page = 1, int size = 20, CancellationToken token = default)
        => portal.RefundsAsync(id, page, size, token);

    /// <summary>Minimal read-only Owner lifecycle; no Manager actions, notes, warnings or actor identifiers.</summary>
    [HttpGet("{id:guid}/lifecycle")]
    public Task<OwnerLifecycleView> Lifecycle(Guid id, CancellationToken token) => portal.LifecycleAsync(id, token);

    /// <summary>Minimal read-only Owner lifecycle history; no actorId, reasons, warnings or timestamp notes.</summary>
    [HttpGet("{id:guid}/lifecycle/history")]
    public Task<Page<OwnerLifecycleEvent>> LifecycleHistory(Guid id, int page = 1, int size = 20, CancellationToken token = default)
        => portal.LifecycleHistoryAsync(id, page, size, token);
}
