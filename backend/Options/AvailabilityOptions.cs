namespace HostGrid.Api.Options;

public sealed class AvailabilityOptions
{
    public int LockTimeoutMilliseconds { get; set; } = 5000;
    public int FinancialLockTimeoutMilliseconds { get; set; } = 10000;
}
