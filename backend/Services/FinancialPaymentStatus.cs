using HostGrid.Api.Enums;

namespace HostGrid.Api.Services;

internal static class FinancialPaymentStatus
{
    internal static PaymentStatus Derive(decimal? entitlement, decimal payments, decimal refunds)
    {
        if (entitlement is null) return PaymentStatus.Unpaid;
        if (payments > 0m && refunds == payments) return PaymentStatus.Refunded;
        if (refunds > 0m && refunds < payments) return PaymentStatus.PartiallyRefunded;
        var netCash = payments - refunds;
        if (netCash >= entitlement.Value) return PaymentStatus.Paid;
        return netCash > 0m ? PaymentStatus.PartiallyPaid : PaymentStatus.Unpaid;
    }
}
