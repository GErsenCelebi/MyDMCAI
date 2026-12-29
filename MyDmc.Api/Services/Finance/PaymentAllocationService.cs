using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.DomainEvents;

namespace MyDmc.Api.Services.Finance
{
    public class AllocatePaymentRequest
    {
        public int? CashflowMilestoneId { get; set; }
        public int? InvoiceId { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public decimal ExchangeRateToEur { get; set; } = 1.000000m;
        public string PaymentMethod { get; set; } = "Bank Transfer";
        public DateTime? PaymentDateUtc { get; set; }
        public string? ReferenceNo { get; set; }
        public string? Notes { get; set; }
        public bool AllowOverpayment { get; set; } = false;
    }

    public class DrawdownProjectDepositRequest
    {
        public int ProjectId { get; set; }
        public int SourceUmbrellaMilestoneId { get; set; }
        public int TargetMilestoneId { get; set; }
        public int? TargetInvoiceId { get; set; }
        public decimal Amount { get; set; }
        public string? ReferenceNo { get; set; }
        public string? Notes { get; set; }
    }

    public class RecordUmbrellaDepositRequest
    {
        public int? ClientId { get; set; }
        public string? Title { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "EUR";
        public string PaymentMethod { get; set; } = "Bank Transfer";
        public DateTime? ReceivedAtUtc { get; set; }
        public string? ReferenceNo { get; set; }
        public string? Notes { get; set; }
    }

    public class AllocationResultDto
    {
        public PaymentAllocation Allocation { get; set; } = null!;
        public CashflowMilestone? Milestone { get; set; }
        public CashflowMilestone? SourceUmbrellaMilestone { get; set; }
        public Invoice? Invoice { get; set; }
    }

    public class AllocationValidationException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public AllocationValidationException(int statusCode, string code, string message) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }
    }

    public class PaymentAllocationService
    {
        private readonly MyDmcDbContext _context;
        private readonly IMediator? _mediator;

        public PaymentAllocationService(MyDmcDbContext context, IMediator? mediator = null)
        {
            _context = context;
            _mediator = mediator;
        }

        public async Task<AllocationResultDto> AllocatePaymentAsync(AllocatePaymentRequest req, string actorEmail, CancellationToken ct = default)
        {
            if (req.Amount <= 0m)
            {
                throw new AllocationValidationException(400, "INVALID_AMOUNT", "Allocation amount must be positive.");
            }
            if (!req.CashflowMilestoneId.HasValue && !req.InvoiceId.HasValue)
            {
                throw new AllocationValidationException(400, "MISSING_TARGET", "Specify CashflowMilestoneId or InvoiceId.");
            }

            var now = req.PaymentDateUtc ?? DateTime.UtcNow;
            decimal normalizedAmount = Math.Round(req.Amount, 2);

            CashflowMilestone? milestone = null;
            Invoice? invoice = null;
            int? tourId = null;
            int? projectId = null;

            if (req.CashflowMilestoneId.HasValue)
            {
                milestone = await _context.CashflowMilestones.FirstOrDefaultAsync(m => m.Id == req.CashflowMilestoneId.Value, ct)
                    ?? throw new AllocationValidationException(404, "MILESTONE_NOT_FOUND", $"Milestone #{req.CashflowMilestoneId.Value} not found.");

                tourId = milestone.TourId;
                projectId = milestone.ProjectId;
            }

            if (req.InvoiceId.HasValue)
            {
                invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == req.InvoiceId.Value, ct)
                    ?? throw new AllocationValidationException(404, "INVOICE_NOT_FOUND", $"Invoice #{req.InvoiceId.Value} not found.");
                tourId ??= invoice.TourId;
                projectId ??= invoice.ProjectId;
            }

            if (tourId.HasValue)
            {
                var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId.Value, ct);
                if (tour != null && tour.AccountingClosed)
                {
                    throw new AllocationValidationException(409, "TOUR_ACCOUNTING_CLOSED", "Tour accounting is closed. Cannot settle while sealed.");
                }
                projectId ??= tour?.ProjectId;
            }

            if (milestone != null)
            {
                decimal alreadySettled = milestone.IsSettled ? Math.Max(milestone.SettledAmount, milestone.Amount) : milestone.SettledAmount;
                decimal remaining = Math.Round(milestone.Amount - alreadySettled, 2);
                if (!req.AllowOverpayment && normalizedAmount > remaining + 0.01m)
                {
                    decimal excess = Math.Round(normalizedAmount - remaining, 2);
                    throw new AllocationValidationException(422, "OVER_ALLOCATION", $"Allocation exceeds open balance by €{excess:F2}.");
                }

                milestone.SettledAmount = Math.Round(alreadySettled + normalizedAmount, 2);
                if (milestone.SettledAmount + 0.01m >= milestone.Amount)
                {
                    milestone.IsSettled = true;
                    milestone.SettledAtUtc ??= now;
                    milestone.Status = MilestoneStatus.Settled;
                }
                else
                {
                    milestone.IsSettled = false;
                    milestone.SettledAtUtc = now;
                    milestone.Status = MilestoneStatus.PartiallySettled;
                }
                milestone.PaymentMethod = req.PaymentMethod;

                if (!req.InvoiceId.HasValue && milestone.LinkedInvoiceId.HasValue)
                {
                    invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == milestone.LinkedInvoiceId.Value, ct);
                }
            }

            if (invoice != null)
            {
                decimal invRemaining = Math.Round(invoice.TotalAmount - invoice.PaidAmount, 2);
                if (milestone == null && !req.AllowOverpayment && normalizedAmount > invRemaining + 0.01m)
                {
                    decimal excess = Math.Round(normalizedAmount - invRemaining, 2);
                    throw new AllocationValidationException(422, "OVER_ALLOCATION", $"Allocation exceeds open invoice balance by €{excess:F2}.");
                }
                invoice.PaidAmount = Math.Round(invoice.PaidAmount + normalizedAmount, 2);
                invoice.PaymentStatus = invoice.PaidAmount + 0.01m >= invoice.TotalAmount
                    ? InvoicePaymentStatus.Paid
                    : (invoice.PaidAmount > 0m ? InvoicePaymentStatus.Partial : InvoicePaymentStatus.Unpaid);
            }

            var allocation = new PaymentAllocation
            {
                ProjectId = projectId,
                TourId = tourId,
                CashflowMilestoneId = milestone?.Id,
                InvoiceId = invoice?.Id,
                Direction = milestone?.Direction ?? (invoice?.Type == InvoiceType.SupplierExpenseAP ? CashflowDirection.Outflow : CashflowDirection.Inflow),
                AllocatedAmount = normalizedAmount,
                Currency = string.IsNullOrWhiteSpace(req.Currency) ? "EUR" : req.Currency.Trim().ToUpperInvariant(),
                ExchangeRateToEur = req.ExchangeRateToEur > 0m ? req.ExchangeRateToEur : 1.0m,
                AllocatedAtUtc = now,
                PaymentMethod = req.PaymentMethod,
                ReferenceNo = req.ReferenceNo,
                Notes = req.Notes,
                CreatedBy = actorEmail
            };

            _context.PaymentAllocations.Add(allocation);
            await _context.SaveChangesAsync(ct);

            // Sprint M12 (#80): Auto-mark linked TourService(s) Done when milestone or invoice settles
            await AutoMarkLinkedServicesSettledAsync(milestone, invoice, actorEmail, now, ct);

            await LogDomainOutboxAsync(tourId, "PaymentAllocated", $"{{\"allocationId\":{allocation.Id},\"amount\":{normalizedAmount}}}", ct);

            return new AllocationResultDto
            {
                Allocation = allocation,
                Milestone = milestone,
                Invoice = invoice
            };
        }

        public async Task<AllocationResultDto> DrawdownProjectDepositAsync(DrawdownProjectDepositRequest req, string actorEmail, CancellationToken ct = default)
        {
            if (req.Amount <= 0m)
            {
                throw new AllocationValidationException(400, "INVALID_AMOUNT", "Drawdown amount must be positive.");
            }
            decimal amount = Math.Round(req.Amount, 2);

            var umbrella = await _context.CashflowMilestones
                .FirstOrDefaultAsync(m => m.Id == req.SourceUmbrellaMilestoneId && m.ProjectId == req.ProjectId && m.SourceType == "UmbrellaDeposit", ct)
                ?? throw new AllocationValidationException(404, "UMBRELLA_DEPOSIT_NOT_FOUND", $"Umbrella deposit milestone #{req.SourceUmbrellaMilestoneId} not found for Project #{req.ProjectId}.");

            decimal availablePool = Math.Round(umbrella.SettledAmount - await GetUmbrellaAllocatedTotalAsync(umbrella.Id, ct), 2);
            if (amount > availablePool + 0.01m)
            {
                throw new AllocationValidationException(422, "INSUFFICIENT_UMBRELLA_POOL", $"Requested drawdown €{amount:F2} exceeds available umbrella deposit pool (€{availablePool:F2}).");
            }

            var child = await _context.CashflowMilestones.FirstOrDefaultAsync(m => m.Id == req.TargetMilestoneId, ct)
                ?? throw new AllocationValidationException(404, "TARGET_MILESTONE_NOT_FOUND", $"Target milestone #{req.TargetMilestoneId} not found.");

            if (child.TourId.HasValue)
            {
                var tour = await _context.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == child.TourId.Value, ct);
                if (tour != null && tour.AccountingClosed)
                {
                    throw new AllocationValidationException(409, "TOUR_ACCOUNTING_CLOSED", "Target tour accounting is closed.");
                }
            }

            decimal childSettled = child.IsSettled ? Math.Max(child.SettledAmount, child.Amount) : child.SettledAmount;
            decimal childRemaining = Math.Round(child.Amount - childSettled, 2);
            if (amount > childRemaining + 0.01m)
            {
                throw new AllocationValidationException(422, "OVER_ALLOCATION", $"Allocation exceeds open balance by €{Math.Round(amount - childRemaining, 2):F2}.");
            }

            var now = DateTime.UtcNow;
            child.SettledAmount = Math.Round(childSettled + amount, 2);
            if (child.SettledAmount + 0.01m >= child.Amount)
            {
                child.IsSettled = true;
                child.SettledAtUtc ??= now;
                child.Status = MilestoneStatus.Settled;
            }
            else
            {
                child.Status = MilestoneStatus.PartiallySettled;
                child.SettledAtUtc = now;
            }

            Invoice? invoice = null;
            int? invId = req.TargetInvoiceId ?? child.LinkedInvoiceId;
            if (invId.HasValue)
            {
                invoice = await _context.Invoices.FirstOrDefaultAsync(i => i.Id == invId.Value, ct);
                if (invoice != null)
                {
                    invoice.PaidAmount = Math.Round(invoice.PaidAmount + amount, 2);
                    invoice.PaymentStatus = invoice.PaidAmount + 0.01m >= invoice.TotalAmount
                        ? InvoicePaymentStatus.Paid
                        : InvoicePaymentStatus.Partial;
                }
            }

            // Track remaining unallocated balance cleanly on Umbrella.Amount - Umbrella.SettledAmount?
            // Umbrella.SettledAmount is original received pool; drawdown decrements umbrella.Amount's remaining unallocated view via Allocations.
            var allocation = new PaymentAllocation
            {
                ProjectId = req.ProjectId,
                TourId = child.TourId,
                CashflowMilestoneId = child.Id,
                SourceUmbrellaMilestoneId = umbrella.Id,
                InvoiceId = invoice?.Id,
                Direction = CashflowDirection.Inflow,
                AllocatedAmount = amount,
                Currency = umbrella.Currency,
                ExchangeRateToEur = umbrella.ExchangeRateToEur > 0m ? umbrella.ExchangeRateToEur : 1.0m,
                AllocatedAtUtc = now,
                PaymentMethod = "Deposit Pool Drawdown",
                ReferenceNo = req.ReferenceNo ?? $"POOL-{umbrella.Id}->{child.Id}",
                Notes = req.Notes ?? $"Allocated from Project Umbrella Deposit #{umbrella.Id}",
                CreatedBy = actorEmail
            };

            _context.PaymentAllocations.Add(allocation);
            await _context.SaveChangesAsync(ct);

            // Sprint M12 (#80): Auto-mark linked TourService(s) Done when child milestone or invoice settles
            await AutoMarkLinkedServicesSettledAsync(child, invoice, actorEmail, now, ct);

            await LogDomainOutboxAsync(child.TourId, "ProjectDepositDrawdown", $"{{\"projectId\":{req.ProjectId},\"amount\":{amount}}}", ct);

            return new AllocationResultDto
            {
                Allocation = allocation,
                Milestone = child,
                SourceUmbrellaMilestone = umbrella,
                Invoice = invoice
            };
        }

        public async Task<CashflowMilestone> RecordUmbrellaDepositAsync(int projectId, RecordUmbrellaDepositRequest req, string actorEmail, CancellationToken ct = default)
        {
            if (req.Amount <= 0m)
            {
                throw new AllocationValidationException(400, "INVALID_AMOUNT", "Deposit amount must be positive.");
            }
            var project = await _context.Projects.Include(p => p.Client).AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct)
                ?? throw new AllocationValidationException(404, "PROJECT_NOT_FOUND", $"Project #{projectId} not found.");

            var clientId = req.ClientId ?? project.ClientId;
            string clientName = project.Client?.Name ?? $"Client #{clientId}";
            decimal amount = Math.Round(req.Amount, 2);
            var receivedAt = req.ReceivedAtUtc ?? DateTime.UtcNow;

            var umbrella = new CashflowMilestone
            {
                ProjectId = projectId,
                TourId = null,
                Direction = CashflowDirection.Inflow,
                Title = string.IsNullOrWhiteSpace(req.Title) ? $"Master Agency Deposit Pool — {project.ProjectCode}" : req.Title.Trim(),
                Counterparty = clientName,
                UnifiedCounterpartyKey = UnifiedCounterpartyResolver.BuildKey("Client", clientId),
                CounterpartyType = "Client",
                CounterpartyId = clientId,
                MilestoneStage = "UmbrellaDeposit",
                SourceType = "UmbrellaDeposit",
                Amount = amount,
                SettledAmount = amount,
                IsSettled = true,
                SettledAtUtc = receivedAt,
                DueDate = receivedAt,
                Status = MilestoneStatus.Settled,
                Currency = string.IsNullOrWhiteSpace(req.Currency) ? "EUR" : req.Currency.Trim().ToUpperInvariant(),
                PaymentMethod = req.PaymentMethod,
                Notes = req.Notes ?? $"Ref: {req.ReferenceNo} | By: {actorEmail}",
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.CashflowMilestones.Add(umbrella);
            await _context.SaveChangesAsync(ct);
            return umbrella;
        }

        private async Task<decimal> GetUmbrellaAllocatedTotalAsync(int umbrellaMilestoneId, CancellationToken ct)
        {
            return await _context.PaymentAllocations
                .AsNoTracking()
                .Where(a => a.SourceUmbrellaMilestoneId == umbrellaMilestoneId)
                .SumAsync(a => a.AllocatedAmount, ct);
        }

        private async Task AutoMarkLinkedServicesSettledAsync(
            CashflowMilestone? milestone,
            Invoice? invoice,
            string actorEmail,
            DateTime now,
            CancellationToken ct)
        {
            var touched = false;
            var actorLabel = string.IsNullOrWhiteSpace(actorEmail) ? "System" : actorEmail;

            if (milestone != null && milestone.IsSettled && milestone.LinkedTourServiceId.HasValue)
            {
                var svc = await _context.TourServices
                    .FirstOrDefaultAsync(s => s.Id == milestone.LinkedTourServiceId.Value, ct);
                if (svc != null &&
                    !string.Equals(svc.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(svc.FinancialCloseStatus, "Waived", StringComparison.OrdinalIgnoreCase))
                {
                    svc.FinancialCloseStatus = "Done";
                    svc.DoneMethod = "CashflowAutoSettled";
                    svc.IsPaid = true;
                    svc.MarkedDoneByName = $"System (via {actorLabel})";
                    svc.MarkedDoneByRole = "CashflowAuto";
                    svc.MarkedDoneAtUtc = now;
                    svc.DoneNotes = $"Auto-settled from CashflowMilestone #{milestone.Id}.";
                    touched = true;
                }
            }

            if (invoice != null && invoice.PaymentStatus == InvoicePaymentStatus.Paid)
            {
                invoice.IsFinanciallyDone = true;
                var linkedSvcIds = await _context.TourServiceInvoiceLinks
                    .Where(l => l.InvoiceId == invoice.Id)
                    .Select(l => l.TourServiceId)
                    .Distinct()
                    .ToListAsync(ct);

                if (linkedSvcIds.Count > 0)
                {
                    var svcs = await _context.TourServices
                        .Where(s => linkedSvcIds.Contains(s.Id))
                        .ToListAsync(ct);
                    foreach (var svc in svcs)
                    {
                        svc.IsPaid = true;
                        if (!string.Equals(svc.FinancialCloseStatus, "Done", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(svc.FinancialCloseStatus, "Waived", StringComparison.OrdinalIgnoreCase))
                        {
                            svc.FinancialCloseStatus = "Done";
                            svc.DoneMethod = "CashflowAutoSettled";
                            svc.MarkedDoneByName = $"System (via {actorLabel})";
                            svc.MarkedDoneByRole = "CashflowAuto";
                            svc.MarkedDoneAtUtc = now;
                        }
                        touched = true;
                    }
                }
            }

            if (touched)
            {
                await _context.SaveChangesAsync(ct);
            }
        }

        private async Task LogDomainOutboxAsync(int? tourId, string eventType, string payloadJson, CancellationToken ct)
        {
            try
            {
                _context.DomainEventOutboxMessages.Add(new DomainEventOutboxMessage
                {
                    MessageId = Guid.NewGuid(),
                    EventType = eventType,
                    AggregateTourId = tourId,
                    PayloadJson = payloadJson,
                    OccurredOnUtc = DateTime.UtcNow,
                    ProcessedOnUtc = DateTime.UtcNow,
                    Status = "Processed"
                });
                await _context.SaveChangesAsync(ct);
            }
            catch
            {
                // Best-effort outbox logging in InMemory/partial schemas
            }
        }
    }
}
