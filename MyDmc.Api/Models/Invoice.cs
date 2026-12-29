using MyDmc.Common.Security;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    public class Invoice : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }
        
        [Required]
        public string Name { get; set; } = string.Empty;

        public int? TourId { get; set; }

        public int? ProjectId { get; set; }

        public string InvoiceNo { get; set; } = string.Empty;
        public DateTime Date { get; set; } = DateTime.UtcNow;
        public DateTime DueDate { get; set; } = DateTime.UtcNow;

        // Sender (From) Details
        public string FromCompany { get; set; } = string.Empty;
        public string FromAddress { get; set; } = string.Empty;
        public string FromTel { get; set; } = string.Empty;
        public string FromVAT { get; set; } = string.Empty;

        // Recipient (To) Details
        public string ToCompany { get; set; } = string.Empty;
        public string ToAddress { get; set; } = string.Empty;

        // Boolean toggle for simple view
        public bool IsSimpleView { get; set; } = false;

        // JSON string to hold the dynamic list of invoice lines
        public string LinesJson { get; set; } = "[]";

        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalAmount { get; set; }

        public string Currency { get; set; } = "EUR";

        // Modernization DDD Finance additive fields (Issue #115)
        public InvoiceType Type { get; set; } = InvoiceType.ClientSalesAR;

        [Column(TypeName = "decimal(18,4)")]
        public decimal ExchangeRateToCzk { get; set; } = 25.0000m;

        public ReconciliationStatus ReconciliationStatus { get; set; } = ReconciliationStatus.Pending;

        public string? VarianceNotes { get; set; }

        public bool NeedsRecalculation { get; set; } = false;

        // Cash Flow Phase 1 AR/AP Sub-Ledger Extensions (Issues #138, #139)
        [Column(TypeName = "decimal(18,2)")]
        public decimal PaidAmount { get; set; } = 0m;

        public InvoicePaymentStatus PaymentStatus { get; set; } = InvoicePaymentStatus.Unpaid;

        [MaxLength(64)]
        public string? UnifiedCounterpartyKey { get; set; }

        [MaxLength(40)]
        public string? CounterpartyType { get; set; }

        public int? CounterpartyId { get; set; }

        // Sprint M12 (#80/#88): Default-Done on upload & uploader attribution
        public bool IsFinanciallyDone { get; set; } = true;
        public int? UploadedByUserId { get; set; }
        [MaxLength(150)]
        public string? UploadedByName { get; set; }
        [MaxLength(80)]
        public string? UploadedByRole { get; set; }
        public DateTime? UploadedAtUtc { get; set; }
        public int? SourceAttachmentId { get; set; }

        public ICollection<InvoiceLine> Lines { get; set; } = new List<InvoiceLine>();

        [System.Text.Json.Serialization.JsonIgnore]
        public Tour? Tour { get; set; }
    }
}
