using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Finance;

namespace MyDmc.Api.Services.ItineraryCopilot
{
    public class HardBookingStatusDto
    {
        public bool LiveHardBookingEnabled { get; set; }
        public bool SafetyLockActive { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class HardBookingPreviewRequest
    {
        public int TourServiceId { get; set; }
        public string? RoomTypeOverride { get; set; }
        public int? RoomCountOverride { get; set; }
    }

    public class HardBookingPreviewResponseDto
    {
        public int TourServiceId { get; set; }
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public string HotelName { get; set; } = string.Empty;
        public bool LiveHardBookingEnabled { get; set; }
        public bool SafetyLockActive { get; set; }
        public string PrebookToken { get; set; } = string.Empty;
        public decimal LockedTotalAmountEur { get; set; }
        public string Currency { get; set; } = "EUR";
        public DateTime CheckInDate { get; set; }
        public DateTime CheckOutDate { get; set; }
        public DateTime FreeCancellationDeadlineUtc { get; set; }
        public bool IsWithinFiveDayCancelGuard { get; set; }
        public int MappedPassengerCount { get; set; }
        public List<string> RoomGuestAssignments { get; set; } = new();
        public string Status { get; set; } = "DryRunPreviewOnly";
    }

    public class HardBookingCommitRequest
    {
        public int TourServiceId { get; set; }
        public string PartnerOrderId { get; set; } = string.Empty;
        public string? PrebookToken { get; set; }
        public string? ActorEmail { get; set; }
        public string? ActorName { get; set; }
        public string? ActorRole { get; set; }
    }

    public class HardBookingCommitResultDto
    {
        public bool IdempotentReplay { get; set; }
        public int TourServiceId { get; set; }
        public string ExternalBookingReference { get; set; } = string.Empty;
        public string PartnerOrderId { get; set; } = string.Empty;
        public string RateHawkStatus { get; set; } = "Confirmed";
        public string VoucherUrl { get; set; } = string.Empty;
        public DateTime FreeCancellationDeadlineUtc { get; set; }
        public int? LinkedApMilestoneId { get; set; }
        public decimal CommittedAmountEur { get; set; }
    }

    public class HardBookingCancelRequest
    {
        public int TourServiceId { get; set; }
        public bool ForceAdminOverride { get; set; }
        public string? Reason { get; set; }
        public string? ActorEmail { get; set; }
        public string? ActorName { get; set; }
        public string? ActorRole { get; set; }
    }

    public class RateHawkHardBookingService
    {
        private readonly MyDmcDbContext _context;
        private readonly IFeatureFlagService? _flags;

        public RateHawkHardBookingService(MyDmcDbContext context, IFeatureFlagService? flags = null)
        {
            _context = context;
            _flags = flags;
        }

        public HardBookingStatusDto GetStatus()
        {
            bool liveEnabled = _flags?.IsEnabled(FeatureFlagKeys.RateHawkLiveHardBooking) ?? false;
            return new HardBookingStatusDto
            {
                LiveHardBookingEnabled = liveEnabled,
                SafetyLockActive = !liveEnabled,
                Message = liveEnabled
                    ? "RateHawk Live Hard-Booking is ENABLED. Commits will lock inventory, issue partner vouchers, and accrue AP milestones."
                    : "Safety Lock ON — Turned off by default (awaiting API_Key details from RateHawk). RateHawkLiveHardBooking feature flag is disabled; all live /order/booking/finish mutations return HTTP 403."
            };
        }

        public async Task<HardBookingPreviewResponseDto> PrebookPreviewAsync(HardBookingPreviewRequest req, CancellationToken ct = default)
        {
            var svc = await _context.TourServices
                .Include(s => s.Tour)
                .FirstOrDefaultAsync(s => s.Id == req.TourServiceId, ct);

            if (svc == null)
            {
                throw new TreasuryDomainException(404, "TOUR_SERVICE_NOT_FOUND", $"TourService #{req.TourServiceId} not found.");
            }

            var status = GetStatus();
            var tour = svc.Tour;
            DateTime checkIn = (svc.StartDate ?? tour?.ArrivalDate ?? DateTime.UtcNow.Date.AddDays(21)).Date;
            DateTime checkOut = (svc.EndDate ?? tour?.EndDate ?? checkIn.AddDays(Math.Max(1, svc.TotalNights ?? 2))).Date;
            DateTime freeCancelUtc = checkIn.AddDays(-7);

            string hotelName = svc.Description ?? "Hotel Allotment";
            if (svc.HotelId.HasValue)
            {
                var h = await _context.Hotels.AsNoTracking().FirstOrDefaultAsync(x => x.Id == svc.HotelId.Value, ct);
                if (h != null) hotelName = h.Name;
            }

            var paxRows = await _context.Passengers
                .AsNoTracking()
                .Where(p => p.TourId == svc.TourId)
                .OrderBy(p => p.RoomNumber)
                .ThenBy(p => p.Id)
                .ToListAsync(ct);

            var roomAssignments = paxRows
                .GroupBy(p => p.RoomNumber ?? 0)
                .Take(25)
                .Select(g =>
                {
                    string names = string.Join(", ", g.Select(x => $"{x.FirstName} {x.LastName}".Trim()));
                    string rType = g.FirstOrDefault()?.RoomType ?? req.RoomTypeOverride ?? svc.RoomType ?? "Double";
                    return g.Key > 0 ? $"Room #{g.Key} ({rType}): {names}" : $"Unassigned Room ({rType}): {names}";
                })
                .ToList();

            decimal totalEur = svc.TotalAmount > 0m
                ? Math.Round(svc.TotalAmount, 2)
                : Math.Round(svc.UnitPrice * Math.Max(1m, svc.Quantity), 2);

            return new HardBookingPreviewResponseDto
            {
                TourServiceId = svc.Id,
                TourId = svc.TourId,
                TourCode = tour?.TourCode ?? $"TOUR-{svc.TourId}",
                HotelName = hotelName,
                LiveHardBookingEnabled = status.LiveHardBookingEnabled,
                SafetyLockActive = status.SafetyLockActive,
                PrebookToken = $"RH-PB-{svc.Id}-{DateTime.UtcNow:yyyyMMddHHmm}",
                LockedTotalAmountEur = totalEur,
                Currency = "EUR",
                CheckInDate = checkIn,
                CheckOutDate = checkOut,
                FreeCancellationDeadlineUtc = freeCancelUtc,
                IsWithinFiveDayCancelGuard = (freeCancelUtc - DateTime.UtcNow).TotalDays <= 5.0,
                MappedPassengerCount = paxRows.Count,
                RoomGuestAssignments = roomAssignments,
                Status = status.LiveHardBookingEnabled ? "ReadyToCommit" : "DryRunPreviewOnly"
            };
        }

        public async Task<HardBookingCommitResultDto> CommitHardBookingAsync(HardBookingCommitRequest req, CancellationToken ct = default)
        {
            // Strict Safety Lock invariant (#63 / #158)
            var lockStatus = GetStatus();
            if (!lockStatus.LiveHardBookingEnabled)
            {
                throw new TreasuryDomainException(
                    403,
                    "RATEHAWK_LIVE_HARD_BOOKING_LOCKED",
                    "Safety Lock ACTIVE: RateHawkLiveHardBooking is disabled. Live /order/booking/finish mutations are blocked.");
            }

            if (string.IsNullOrWhiteSpace(req.PartnerOrderId))
            {
                throw new TreasuryDomainException(400, "PARTNER_ORDER_ID_REQUIRED", "PartnerOrderId is required for idempotent RateHawk commit.");
            }

            string partnerOrderId = req.PartnerOrderId.Trim();
            var svc = await _context.TourServices
                .Include(s => s.Tour)
                .FirstOrDefaultAsync(s => s.Id == req.TourServiceId, ct);

            if (svc == null)
            {
                throw new TreasuryDomainException(404, "TOUR_SERVICE_NOT_FOUND", $"TourService #{req.TourServiceId} not found.");
            }

            // PartnerOrderId idempotency check
            if (svc.IsHardBooked && string.Equals(svc.PartnerOrderId, partnerOrderId, StringComparison.OrdinalIgnoreCase))
            {
                return new HardBookingCommitResultDto
                {
                    IdempotentReplay = true,
                    TourServiceId = svc.Id,
                    ExternalBookingReference = svc.ExternalBookingReference ?? string.Empty,
                    PartnerOrderId = partnerOrderId,
                    RateHawkStatus = svc.RateHawkStatus ?? "Confirmed",
                    VoucherUrl = svc.VoucherUrl ?? string.Empty,
                    FreeCancellationDeadlineUtc = svc.FreeCancellationDeadlineUtc ?? DateTime.UtcNow.AddDays(10),
                    LinkedApMilestoneId = svc.LinkedApMilestoneId,
                    CommittedAmountEur = Math.Round(svc.TotalAmount, 2)
                };
            }

            DateTime checkIn = (svc.StartDate ?? svc.Tour?.ArrivalDate ?? DateTime.UtcNow.Date.AddDays(21)).Date;
            DateTime freeCancelUtc = checkIn.AddDays(-7);
            if (freeCancelUtc < DateTime.UtcNow.AddDays(7))
            {
                freeCancelUtc = DateTime.UtcNow.AddDays(10);
            }

            string extRef = $"RH-ORD-{DateTime.UtcNow:yyyyMMdd}-{svc.Id}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";
            string voucherUrl = $"/api/ratehawk/hard-booking/voucher/{svc.Id}?ref={extRef}";
            decimal committedAmt = svc.TotalAmount > 0m ? Math.Round(svc.TotalAmount, 2) : Math.Round(svc.UnitPrice * Math.Max(1m, svc.Quantity), 2);

            string hotelCounterparty = svc.Description ?? "RateHawk Hotel Supplier";
            if (svc.HotelId.HasValue)
            {
                var h = await _context.Hotels.AsNoTracking().FirstOrDefaultAsync(x => x.Id == svc.HotelId.Value, ct);
                if (h != null) hotelCounterparty = h.Name;
            }

            var apMilestone = new CashflowMilestone
            {
                TourId = svc.TourId,
                ProjectId = svc.Tour?.ProjectId,
                Direction = CashflowDirection.Outflow,
                Title = $"RateHawk Hotel Prepayment — {hotelCounterparty}",
                Counterparty = hotelCounterparty,
                UnifiedCounterpartyKey = "HOTEL:RATEHAWK",
                CounterpartyType = "HOTEL:RATEHAWK",
                CounterpartyId = svc.HotelId,
                MilestoneStage = "Prepayment",
                SourceType = "RateHawkAp",
                LinkedTourServiceId = svc.Id,
                Amount = committedAmt,
                Currency = "EUR",
                DueDate = freeCancelUtc.AddDays(-2),
                Status = MilestoneStatus.Pending,
                Notes = $"Auto-accrued by RateHawk Hard-Booking {extRef} (PartnerOrderId={partnerOrderId})"
            };

            _context.CashflowMilestones.Add(apMilestone);
            await _context.SaveChangesAsync(ct);

            svc.ExternalBookingReference = extRef;
            svc.PartnerOrderId = partnerOrderId;
            svc.RateHawkStatus = "Confirmed";
            svc.FreeCancellationDeadlineUtc = freeCancelUtc;
            svc.VoucherUrl = voucherUrl;
            svc.LinkedApMilestoneId = apMilestone.Id;
            svc.IsHardBooked = true;

            _context.AuditLogs.Add(new AuditLog
            {
                UserName = string.IsNullOrWhiteSpace(req.ActorName) ? "System" : req.ActorName,
                UserEmail = req.ActorEmail ?? string.Empty,
                UserRole = req.ActorRole ?? "Administrator",
                Action = "UPDATE",
                EntityName = "TourService",
                EntityId = svc.Id.ToString(),
                Summary = $"Committed RateHawk Hard-Booking {extRef} for Tour #{svc.TourId} (€{committedAmt:N2}) & created AP Milestone #{apMilestone.Id}",
                Timestamp = DateTime.UtcNow
            });

            await _context.SaveChangesAsync(ct);

            return new HardBookingCommitResultDto
            {
                IdempotentReplay = false,
                TourServiceId = svc.Id,
                ExternalBookingReference = extRef,
                PartnerOrderId = partnerOrderId,
                RateHawkStatus = "Confirmed",
                VoucherUrl = voucherUrl,
                FreeCancellationDeadlineUtc = freeCancelUtc,
                LinkedApMilestoneId = apMilestone.Id,
                CommittedAmountEur = committedAmt
            };
        }

        public async Task<object> CancelHardBookingAsync(HardBookingCancelRequest req, CancellationToken ct = default)
        {
            var svc = await _context.TourServices.FirstOrDefaultAsync(s => s.Id == req.TourServiceId, ct);
            if (svc == null)
            {
                throw new TreasuryDomainException(404, "TOUR_SERVICE_NOT_FOUND", $"TourService #{req.TourServiceId} not found.");
            }

            if (!svc.IsHardBooked || string.Equals(svc.RateHawkStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
            {
                throw new TreasuryDomainException(400, "NOT_ACTIVE_HARD_BOOKING", "No active RateHawk hard-booking found on this service.");
            }

            bool isAdminRole = string.Equals(req.ActorRole, "Administrator", StringComparison.OrdinalIgnoreCase)
                               || string.Equals(req.ActorRole, "TourAdmin", StringComparison.OrdinalIgnoreCase);

            if (svc.FreeCancellationDeadlineUtc.HasValue)
            {
                double daysRemaining = (svc.FreeCancellationDeadlineUtc.Value - DateTime.UtcNow).TotalDays;
                if (daysRemaining <= 5.0 && !(req.ForceAdminOverride && isAdminRole))
                {
                    throw new TreasuryDomainException(
                        409,
                        "CANCELLATION_WINDOW_GUARD",
                        $"5-Day Free-Cancellation Guard Triggered: only {Math.Round(daysRemaining, 1)} days remain before deadline ({svc.FreeCancellationDeadlineUtc.Value:yyyy-MM-dd}). Administrator/TourAdmin force override required.");
                }
            }

            svc.RateHawkStatus = "Cancelled";
            if (svc.LinkedApMilestoneId.HasValue)
            {
                var ms = await _context.CashflowMilestones.FirstOrDefaultAsync(m => m.Id == svc.LinkedApMilestoneId.Value, ct);
                if (ms != null && !ms.IsSettled)
                {
                    ms.Status = MilestoneStatus.Cancelled;
                    ms.Notes = $"{ms.Notes} | Cancelled via RateHawk Hard-Booking Guard";
                }
            }

            _context.AuditLogs.Add(new AuditLog
            {
                UserName = string.IsNullOrWhiteSpace(req.ActorName) ? "System" : req.ActorName,
                UserEmail = req.ActorEmail ?? string.Empty,
                UserRole = req.ActorRole ?? "Administrator",
                Action = "UPDATE",
                EntityName = "TourService",
                EntityId = svc.Id.ToString(),
                Summary = $"Cancelled RateHawk Hard-Booking {svc.ExternalBookingReference} (Override={req.ForceAdminOverride}): {req.Reason ?? "Operational cancellation"}",
                Timestamp = DateTime.UtcNow
            });

            await _context.SaveChangesAsync(ct);

            return new
            {
                tourServiceId = svc.Id,
                externalBookingReference = svc.ExternalBookingReference,
                rateHawkStatus = svc.RateHawkStatus,
                linkedApMilestoneCancelled = svc.LinkedApMilestoneId
            };
        }
    }
}
