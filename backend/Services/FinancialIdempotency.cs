using HostGrid.Api.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

internal static class FinancialIdempotency
{
    internal static string? NormalizeText(string? value) => value?.Trim();

    internal static string? NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var key = value.Trim();
        if (key.Length > 450)
            throw new SecurityRequestException(400, "The idempotency key is too long.", "idempotency_key_invalid");
        return key;
    }

    internal static async Task SaveNewAsync(DbContext db, string index, CancellationToken token)
    {
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException error) when (error.GetBaseException() is SqlException { Number: 2601 or 2627 } sql &&
            sql.Message.Contains(index, StringComparison.Ordinal))
        {
            throw Conflict();
        }
    }

    internal static SecurityRequestException Conflict()
        => new(409, "Idempotency key reused with different content.", "idempotency_conflict");
}
