using HostGrid.Api.DTOs.Booking;
using HostGrid.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HostGrid.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/organizations/{organizationId:guid}/reservations/{reservationId:guid}/financial-operations")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinancialOperationsController(DurableFinancialOperations operations) : ControllerBase
{
    /// <summary>
    /// Prepares a durable financial operation under the reservation-scoped active slot. Preparation never
    /// creates a financial movement; execution is a separate explicit action.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Prepare(Guid reservationId, [FromBody] FinancialOperationPrepareRequest request, CancellationToken token)
    {
        var observed = await operations.ObserveAsync(reservationId, token);
        var operation = await operations.PrepareAsync(reservationId, request.ClientRequestId, (HostGrid.Api.Entities.Finance.FinancialOperationKind)request.Kind, operations.MapIntent(request.Intent), observed, token);
        return Created($"/api/v1/organizations/{operations.OrganizationId}/reservations/{reservationId}/financial-operations/{operation.Id}", operations.ToPreparedStatusResponse(operation));
    }

    /// <summary>
    /// Executes the exact prepared intent by durable operation identity. Only the initiating authorized
    /// Manager may execute, and only while the operation is Prepared.
    /// </summary>
    [HttpPost("{operationId:guid}/execute")]
    public async Task<IActionResult> Execute(Guid reservationId, Guid operationId, CancellationToken token)
    {
        var operation = await operations.ExecuteAsync(reservationId, operationId, token);
        return Ok(operations.ToStatusResponse(operation));
    }

    /// <summary>
    /// Returns the authoritative durable operation status. The minimal typed intent is exposed only to the
    /// initiating Manager while the operation is Prepared, and only when requested.
    /// </summary>
    [HttpGet("{operationId:guid}")]
    public async Task<IActionResult> Status(Guid reservationId, Guid operationId, CancellationToken token, [FromQuery] bool? includeIntent = null)
        => Ok(await operations.StatusAsync(reservationId, operationId, includeIntent ?? false, token));

    /// <summary>
    /// Returns reservation-scoped durable operation discovery with an active prepared entry and bounded
    /// terminal history.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Discover(Guid reservationId, CancellationToken token, [FromQuery] int? limit = 20, [FromQuery] string? before = null)
        => Ok(await operations.DiscoverAsync(reservationId, limit ?? 20, before, token));

    /// <summary>
    /// Abandons a prepared durable operation after the server proved no committed mutation exists.
    /// </summary>
    [HttpPost("{operationId:guid}/abandon")]
    public async Task<IActionResult> Abandon(Guid reservationId, Guid operationId, CancellationToken token)
    {
        var operation = await operations.AbandonAsync(reservationId, operationId, token);
        return Ok(operations.ToStatusResponse(operation));
    }
}
