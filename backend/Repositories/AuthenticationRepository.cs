using HostGrid.Api.Data;
using HostGrid.Api.Entities.Identity;
using HostGrid.Api.Entities.Organization;
using HostGrid.Api.Options;
using HostGrid.Api.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace HostGrid.Api.Repositories;

public sealed class AuthenticationRepository(HostGridDbContext database, IOptions<AvailabilityOptions> availability)
{
    internal HostGridDbContext Database => database;
    internal DbSet<RefreshToken> Sessions => database.Set<RefreshToken>();
    internal DbSet<LoginChallenge> Challenges => database.Set<LoginChallenge>();

    internal async Task<IDbContextTransaction> LockAsync(string resource, CancellationToken token)
    {
        var transaction = await database.Database.BeginTransactionAsync(token);
        try
        {
            await LockResourceAsync(resource, token);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    internal Task LockResourceAsync(string resource, CancellationToken token)
        => LockResourceAsync(resource, 10000, 51003, token);

    internal async Task LockFinancialAsync(Guid reservationId, CancellationToken token)
    {
        try
        {
            await LockResourceAsync("reservation-financial:" + reservationId, availability.Value.FinancialLockTimeoutMilliseconds, 51004, token);
        }
        catch (SqlException error) when (error.Number is 51004 or 51005 or 51006)
        {
            token.ThrowIfCancellationRequested();
            throw error.Number switch
            {
                51004 => new SecurityRequestException(503, "Reservation finances are busy. Try again.", "financial_lock_timeout"),
                51005 => new SecurityRequestException(503, "The financial lock was cancelled. Try again.", "financial_lock_cancelled"),
                _ => new SecurityRequestException(503, "Reservation finances are busy. Try again.", "financial_lock_deadlock")
            };
        }
    }

    private Task LockResourceAsync(string resource, int timeout, int timeoutError, CancellationToken token)
    {
        var name = "hostgrid:auth:" + resource;
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int, @timeoutError int = {timeoutError};
            EXEC @result = sp_getapplock @Resource = {name}, @LockMode = 'Exclusive',
                @LockOwner = 'Transaction', @LockTimeout = {timeout};
            IF @result = -1 THROW @timeoutError, 'Application lock timed out.', 1;
            IF @timeoutError = 51004 AND @result = -2 THROW 51005, 'Application lock was cancelled.', 1;
            IF @timeoutError = 51004 AND @result = -3 THROW 51006, 'Application lock deadlock.', 1;
            IF @result < 0 THROW 51003, 'Could not acquire authentication lock.', 1;
            """, token);
    }

    internal async Task RevokeAsync(Guid userId, DateTime now, CancellationToken token, Guid? family = null)
    {
        await Sessions.Where(row => row.UserId == userId && row.RevokedAt == null &&
                (family == null || row.FamilyId == family))
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.RevokedAt, now), token);
    }

    // Identity resolution precedes tenant selection. This lookup is constrained to the verified account.
    internal IQueryable<OrganizationMember> ActiveMemberships(Guid userId)
        => database.Set<OrganizationMember>().IgnoreQueryFilters().AsNoTracking()
            .Where(member => member.UserId == userId && member.IsActive &&
                database.Set<Organization>().IgnoreQueryFilters()
                    .Any(organization => organization.Id == member.OrganizationId && organization.IsActive));

    internal IQueryable<Owner> ActiveOwners(Guid userId)
        => database.Set<Owner>().IgnoreQueryFilters().AsNoTracking()
            .Where(owner => owner.UserId == userId && owner.IsActive);
}
