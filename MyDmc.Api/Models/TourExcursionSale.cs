using MyDmc.Common.Security;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace MyDmc.Api.Models
{
    public class TourExcursionSale : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        public int TourId { get; set; }
        public int PassengerId { get; set; }
        
        // Nullable when sold as part of an ExcursionPackage
        public int? ExcursionId { get; set; }

        // Nullable when sold as a standalone excursion
        public int? ExcursionPackageId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal UnitPrice { get; set; }
        public bool IsCustomPrice { get; set; } = false;

        public string PaymentMethod { get; set; } = "Cash EUR"; // "Cash EUR", "Credit Card", "Agency Office"
        public bool IsSettled { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? SettledAt { get; set; }
        public string? SettledBy { get; set; }

        [JsonIgnore]
        public Tour? Tour { get; set; }

        [JsonIgnore]
        public Passenger? Passenger { get; set; }

        [JsonIgnore]
        public Excursion? Excursion { get; set; }

        [JsonIgnore]
        public ExcursionPackage? ExcursionPackage { get; set; }
    }
}
