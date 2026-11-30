using HostGrid.Api.Data;
using HostGrid.Api.Entities.Finance;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

internal static class FinancialMutationGuard
{
    // Callers hold the reservation-financial lock through their commit.
    internal static async Task EnsureClearAsync(HostGridDbContext db, Guid reservationId, CancellationToken token)
    {
        if (await db.Set<FinancialOperation>().AnyAsync(row =>
            row.ReservationId == reservationId && row.State == FinancialOperationState.Prepared, token))
            throw new SecurityRequestException(409, "Resolve the prepared financial operation first.", "financial_operation_pending");
    }

    /// <summary>
    /// Mandatory preparation cutover. Legacy public wrappers throw this only after an authorized
    /// equivalent historical replay has been resolved, and never from the locked cores used by
    /// internal durable execution.
    /// </summary>
    internal static SecurityRequestException PreparationRequired() =>
        new(409, "Prepare this financial operation before executing it.", "financial_preparation_required");
}
