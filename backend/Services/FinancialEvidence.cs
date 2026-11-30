using HostGrid.Api.DTOs.Properties;
using HostGrid.Api.Entities.Booking;
using HostGrid.Api.Entities.Document;
using HostGrid.Api.Entities.System;
using HostGrid.Api.Mappers;
using HostGrid.Api.Repositories;
using HostGrid.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace HostGrid.Api.Services;

public sealed class FinancialEvidence(ReservationRepository repository, AuthenticationRepository locks,
    PortfolioAccess access, PortfolioAudit audit, ReservationEvidence evidence)
{
    private HostGrid.Api.Data.HostGridDbContext Database => repository.Database;

    internal async Task<FileView> AttachPaymentAsync(Guid reservationId, Guid paymentId, IFormFile? upload,
        CancellationToken token)
    {
        access.EnsureBookingManager();
        var reservation = await repository.Reservations.SingleOrDefaultAsync(row => row.Id == reservationId, token)
            ?? throw ReservationMissing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);
        var current = await Database.Set<ReservationPayment>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == paymentId && row.ReservationId == reservationId, token)
            ?? throw PaymentMissing();
        if (current.IsReversed)
            throw new SecurityRequestException(409, "Evidence cannot be attached to a reversed payment.", "payment_already_reversed");
        if (current.EvidenceFileId is not null)
            throw new SecurityRequestException(409, "Payment evidence is already attached.", "financial_evidence_already_attached");

        var file = await evidence.StageFinancialAsync(upload, token);
        var commitStarted = false;
        try
        {
            await using var transaction = await Database.Database.BeginTransactionAsync(token);
            await LockAttachmentAsync(reservation, token);
            var payment = await Database.Set<ReservationPayment>().SingleOrDefaultAsync(row =>
                row.Id == paymentId && row.ReservationId == reservationId, token) ?? throw PaymentMissing();
            if (payment.IsReversed)
                throw new SecurityRequestException(409, "Evidence cannot be attached to a reversed payment.", "payment_already_reversed");
            if (payment.EvidenceFileId is not null)
                throw new SecurityRequestException(409, "Payment evidence is already attached.", "financial_evidence_already_attached");
            Database.Add(file);
            payment.EvidenceFileId = file.Id;
            audit.Record("payment_evidence_attached", "Reservation", reservation.Id, newValues: AttachmentAudit(payment.Id));
            await Database.SaveChangesAsync(token);
            commitStarted = true;
            await transaction.CommitAsync(token);
        }
        catch
        {
            if (!commitStarted)
                await evidence.DeleteAsync(file);
            throw;
        }
        return PortfolioMapper.File(file.Id, file, null, evidence.CanRead(file));
    }

    internal async Task<FileView> AttachRefundAsync(Guid reservationId, Guid refundId, IFormFile? upload,
        CancellationToken token)
    {
        access.EnsureBookingManager();
        var reservation = await repository.Reservations.SingleOrDefaultAsync(row => row.Id == reservationId, token)
            ?? throw ReservationMissing();
        await access.PropertyAsync(reservation.PropertyId, true, token, tracking: false);
        var current = await Database.Set<ReservationRefund>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == refundId && row.ReservationId == reservationId, token)
            ?? throw RefundMissing();
        if (current.IsReversed)
            throw new SecurityRequestException(409, "Evidence cannot be attached to a reversed refund.", "refund_already_reversed");
        if (current.EvidenceFileId is not null)
            throw new SecurityRequestException(409, "Refund evidence is already attached.", "financial_evidence_already_attached");

        var file = await evidence.StageFinancialAsync(upload, token);
        var commitStarted = false;
        try
        {
            await using var transaction = await Database.Database.BeginTransactionAsync(token);
            await LockAttachmentAsync(reservation, token);
            var refund = await Database.Set<ReservationRefund>().SingleOrDefaultAsync(row =>
                row.Id == refundId && row.ReservationId == reservationId, token) ?? throw RefundMissing();
            if (refund.IsReversed)
                throw new SecurityRequestException(409, "Evidence cannot be attached to a reversed refund.", "refund_already_reversed");
            if (refund.EvidenceFileId is not null)
                throw new SecurityRequestException(409, "Refund evidence is already attached.", "financial_evidence_already_attached");
            Database.Add(file);
            refund.EvidenceFileId = file.Id;
            audit.Record("refund_evidence_attached", "Reservation", reservation.Id, newValues: AttachmentAudit(refund.Id));
            await Database.SaveChangesAsync(token);
            commitStarted = true;
            await transaction.CommitAsync(token);
        }
        catch
        {
            if (!commitStarted)
                await evidence.DeleteAsync(file);
            throw;
        }
        return PortfolioMapper.File(file.Id, file, null, evidence.CanRead(file));
    }

    internal async Task<Guid?> OriginalReferenceAsync(Guid reservationId, Guid entryId, Guid? currentReference,
        string attachmentAction, CancellationToken token)
    {
        if (currentReference is null) return null;
        var details = AttachmentAudit(entryId);
        var attachedLater = await Database.Set<AuditLog>().AsNoTracking().AnyAsync(row =>
            row.ResourceId == reservationId && row.Action == attachmentAction && row.NewValuesJson == details, token);
        return attachedLater ? null : currentReference;
    }

    private static string AttachmentAudit(Guid entryId) =>
        System.Text.Json.JsonSerializer.Serialize(new { FinancialEntryId = entryId });

    private async Task LockAttachmentAsync(Reservation reservation, CancellationToken token)
    {
        var propertyId = reservation.PropertyId;
        await locks.LockResourceAsync("property:" + propertyId, token);
        await locks.LockFinancialAsync(reservation.Id, token);
        await FinancialMutationGuard.EnsureClearAsync(Database, reservation.Id, token);
        await Database.Entry(reservation).ReloadAsync(token);
        if (Database.Entry(reservation).State == EntityState.Detached) throw ReservationMissing();
        if (reservation.PropertyId != propertyId) throw AvailabilityTransactions.Stale();
        await access.PropertyAsync(propertyId, true, token, tracking: false);
    }

    internal async Task<(Stream Content, string Name)> PaymentAsync(Guid reservationId, Guid paymentId,
        CancellationToken token)
    {
        var reservation = await repository.Reservations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == reservationId, token) ?? throw ReservationMissing();
        await access.PropertyAsync(reservation.PropertyId, false, token, tracking: false);
        var payment = await Database.Set<ReservationPayment>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == paymentId && row.ReservationId == reservationId, token)
            ?? throw PaymentMissing();
        if (payment.EvidenceFileId is not Guid fileId) throw EvidenceMissing();
        var file = await Database.Set<StoredFile>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == fileId, token);
        return await evidence.DownloadAsync(file, token);
    }

    internal async Task<(Stream Content, string Name)> RefundAsync(Guid reservationId, Guid refundId,
        CancellationToken token)
    {
        var reservation = await repository.Reservations.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == reservationId, token) ?? throw ReservationMissing();
        await access.PropertyAsync(reservation.PropertyId, false, token, tracking: false);
        var refund = await Database.Set<ReservationRefund>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == refundId && row.ReservationId == reservationId, token)
            ?? throw RefundMissing();
        if (refund.EvidenceFileId is not Guid fileId) throw EvidenceMissing();
        var file = await Database.Set<StoredFile>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == fileId, token);
        return await evidence.DownloadAsync(file, token);
    }

    internal async Task ValidateReferenceAsync(Guid? fileId, Guid? allowedPaymentId, Guid? allowedRefundId,
        CancellationToken token)
    {
        if (fileId is not Guid id) return;
        var file = await Database.Set<StoredFile>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && row.ArchivedAt == null, token);
        if (file is null)
            throw new SecurityRequestException(400, "The financial evidence is unavailable.", "financial_evidence_invalid");
        if (!evidence.CanRead(file))
            throw new SecurityRequestException(422, "The financial evidence has not passed the document scan policy.",
                "financial_evidence_unreadable");
        var usedByPayment = await Database.Set<ReservationPayment>().AnyAsync(row =>
            row.EvidenceFileId == id && (allowedPaymentId == null || row.Id != allowedPaymentId), token);
        var usedByRefund = await Database.Set<ReservationRefund>().AnyAsync(row =>
            row.EvidenceFileId == id && (allowedRefundId == null || row.Id != allowedRefundId), token);
        if (usedByPayment || usedByRefund)
            throw new SecurityRequestException(409, "The financial evidence is already attached to another record.",
                "financial_evidence_reused");
    }

    private static SecurityRequestException ReservationMissing() => new(404, "Reservation not found.", "reservation_not_found");
    private static SecurityRequestException PaymentMissing() => new(404, "Payment not found.", "payment_not_found");
    private static SecurityRequestException RefundMissing() => new(404, "Refund not found.", "refund_not_found");
    private static SecurityRequestException EvidenceMissing() => new(404, "Financial evidence not found.", "financial_evidence_not_found");
}
