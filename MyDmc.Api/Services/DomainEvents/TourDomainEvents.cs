using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Services.DomainEvents
{
    // =========================================================================
    // 5-Event Reactive Domain Catalog (Issues #113, #116)
    // =========================================================================

    public sealed record TourServiceModifiedEvent(
        int TourId,
        int? TourServiceId,
        string ChangeType,
        bool AffectsSupplierCost = true,
        string? CorrelationId = null) : INotification;

    public sealed record PassengerManifestChangedEvent(
        int TourId,
        string ChangeType,
        int PassengerDelta = 0,
        string? CorrelationId = null) : INotification;

    public sealed record ExcursionSaleRecordedEvent(
        int TourId,
        int TicketsCount,
        decimal GrossTotal,
        decimal CashTotal,
        decimal CreditCardTotal,
        decimal AgencyOfficeTotal,
        string? CorrelationId = null) : INotification;

    public sealed record SupplierBillMatchedEvent(
        int TourId,
        int InvoiceId,
        ReconciliationStatus ReconciliationStatus,
        decimal VarianceAmount,
        string? CorrelationId = null) : INotification;

    public sealed record TourAccountingClosedEvent(
        int TourId,
        bool IsClosed,
        string? ActorName = null,
        string? CorrelationId = null) : INotification;

    // =========================================================================
    // Reactive MediatR Handlers + SQL Transactional Outbox Writers
    // =========================================================================

    public class TourServiceModifiedEventHandler : INotificationHandler<TourServiceModifiedEvent>
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService _ledgerService;

        public TourServiceModifiedEventHandler(MyDmcDbContext context, ITourFinancialLedgerService ledgerService)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        public async Task Handle(TourServiceModifiedEvent notification, CancellationToken cancellationToken)
        {
            // Flag draft/unsealed supplier AP invoices for recalculation when operational costs change
            if (notification.AffectsSupplierCost)
            {
                var draftApInvoices = await _context.Invoices
                    .Include(i => i.Lines)
                    .Where(i => i.TourId == notification.TourId
                             && i.Type == InvoiceType.SupplierExpenseAP
                             && i.ReconciliationStatus != ReconciliationStatus.Resolved)
                    .ToListAsync(cancellationToken);

                bool anyFlagged = false;
                foreach (var inv in draftApInvoices)
                {
                    bool isLinkedOrUnlined = !notification.TourServiceId.HasValue
                        || inv.Lines.Count == 0
                        || inv.Lines.Any(l => l.TourServiceId == notification.TourServiceId.Value);

                    if (isLinkedOrUnlined && !inv.NeedsRecalculation)
                    {
                        inv.NeedsRecalculation = true;
                        anyFlagged = true;
                    }
                }

                if (anyFlagged)
                {
                    await _context.SaveChangesAsync(cancellationToken);
                }
            }

            await _ledgerService.RecalculateLedgerAsync(
                notification.TourId,
                $"TourServiceModified:{notification.ChangeType}",
                notification.CorrelationId,
                writeOutbox: false,
                cancellationToken);

            await OutboxWriter.RecordAsync(
                _context,
                nameof(TourServiceModifiedEvent),
                notification.TourId,
                notification.CorrelationId,
                notification,
                cancellationToken);
        }
    }

    public class PassengerManifestChangedEventHandler : INotificationHandler<PassengerManifestChangedEvent>
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService _ledgerService;

        public PassengerManifestChangedEventHandler(MyDmcDbContext context, ITourFinancialLedgerService ledgerService)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        public async Task Handle(PassengerManifestChangedEvent notification, CancellationToken cancellationToken)
        {
            await _ledgerService.RecalculateLedgerAsync(
                notification.TourId,
                $"PassengerManifestChanged:{notification.ChangeType}",
                notification.CorrelationId,
                writeOutbox: false,
                cancellationToken);

            await OutboxWriter.RecordAsync(
                _context,
                nameof(PassengerManifestChangedEvent),
                notification.TourId,
                notification.CorrelationId,
                notification,
                cancellationToken);
        }
    }

    public class ExcursionSaleRecordedEventHandler : INotificationHandler<ExcursionSaleRecordedEvent>
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService _ledgerService;

        public ExcursionSaleRecordedEventHandler(MyDmcDbContext context, ITourFinancialLedgerService ledgerService)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        public async Task Handle(ExcursionSaleRecordedEvent notification, CancellationToken cancellationToken)
        {
            await _ledgerService.RecalculateLedgerAsync(
                notification.TourId,
                "ExcursionSaleRecorded",
                notification.CorrelationId,
                writeOutbox: false,
                cancellationToken);

            await OutboxWriter.RecordAsync(
                _context,
                nameof(ExcursionSaleRecordedEvent),
                notification.TourId,
                notification.CorrelationId,
                notification,
                cancellationToken);
        }
    }

    public class SupplierBillMatchedEventHandler : INotificationHandler<SupplierBillMatchedEvent>
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService _ledgerService;

        public SupplierBillMatchedEventHandler(MyDmcDbContext context, ITourFinancialLedgerService ledgerService)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        public async Task Handle(SupplierBillMatchedEvent notification, CancellationToken cancellationToken)
        {
            await _ledgerService.RecalculateLedgerAsync(
                notification.TourId,
                $"SupplierBillMatched:{notification.ReconciliationStatus}",
                notification.CorrelationId,
                writeOutbox: false,
                cancellationToken);

            await OutboxWriter.RecordAsync(
                _context,
                nameof(SupplierBillMatchedEvent),
                notification.TourId,
                notification.CorrelationId,
                notification,
                cancellationToken);
        }
    }

    public class TourAccountingClosedEventHandler : INotificationHandler<TourAccountingClosedEvent>
    {
        private readonly MyDmcDbContext _context;
        private readonly ITourFinancialLedgerService _ledgerService;

        public TourAccountingClosedEventHandler(MyDmcDbContext context, ITourFinancialLedgerService ledgerService)
        {
            _context = context;
            _ledgerService = ledgerService;
        }

        public async Task Handle(TourAccountingClosedEvent notification, CancellationToken cancellationToken)
        {
            var ledger = await _ledgerService.RecalculateLedgerAsync(
                notification.TourId,
                notification.IsClosed ? "TourAccountingClosed" : "TourAccountingReopened",
                notification.CorrelationId,
                writeOutbox: false,
                cancellationToken);

            if (ledger != null && ledger.IsAccountingSealed != notification.IsClosed)
            {
                ledger.IsAccountingSealed = notification.IsClosed;
                ledger.LastCalculatedUtc = DateTime.UtcNow;
                await _context.SaveChangesAsync(cancellationToken);
            }

            await OutboxWriter.RecordAsync(
                _context,
                nameof(TourAccountingClosedEvent),
                notification.TourId,
                notification.CorrelationId,
                notification,
                cancellationToken);
        }
    }

    internal static class OutboxWriter
    {
        public static async Task RecordAsync<T>(
            MyDmcDbContext context,
            string eventType,
            int? aggregateTourId,
            string? correlationId,
            T payload,
            CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            context.DomainEventOutboxMessages.Add(new DomainEventOutboxMessage
            {
                MessageId = Guid.NewGuid(),
                EventType = eventType,
                AggregateTourId = aggregateTourId,
                CorrelationId = correlationId,
                PayloadJson = JsonSerializer.Serialize(payload),
                OccurredOnUtc = now,
                ProcessedOnUtc = now,
                Status = "Processed"
            });

            await context.SaveChangesAsync(cancellationToken);
        }
    }
}
