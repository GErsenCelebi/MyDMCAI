using MyDmc.Common.Security;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MyDmc.Api.Models
{
    [Table("ExcelFieldDefinitions")]
    public class ExcelFieldDefinition : ITenantScopedEntity
    {
        public int TenantId { get; set; } = 0;

        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(50)]
        public string EntityScope { get; set; } = "Passenger"; // Passenger, Tour, Hotel, Excursion, Flight

        [Required]
        [StringLength(100)]
        public string FieldKey { get; set; } = string.Empty; // DateOfBirth, FirstName, LastName, PassportNumber, RoomType, etc.

        [Required]
        [StringLength(150)]
        public string DisplayName { get; set; } = string.Empty;

        [StringLength(30)]
        public string DataType { get; set; } = "String"; // String, Date, Integer, Decimal, Enum

        public bool IsRequired { get; set; } = false;

        public int DefaultPriority { get; set; } = 50;

        [StringLength(500)]
        public string? ExclusionTokens { get; set; } // comma separated e.g. "issue,expiry,verilis,bitis"

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public List<ExcelFieldTag> Tags { get; set; } = new();

        public List<ExcelFieldAllowedValue> AllowedValues { get; set; } = new();
    }
}
