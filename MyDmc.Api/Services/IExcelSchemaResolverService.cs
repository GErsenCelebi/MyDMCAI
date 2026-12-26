using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services
{
    public class SchemaMatchResult
    {
        public string TargetFieldKey { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string EntityScope { get; set; } = "Passenger";
        public string MatchedHeader { get; set; } = string.Empty;
        public int ColumnIndex { get; set; } // 1-based ClosedXML index
        public double Confidence { get; set; }
        public string MatchTier { get; set; } = string.Empty; // Tier1_Exact, Tier2_Normalized, Tier3_Fuzzy, Tier4_Semantic
        public bool IsAmbiguous { get; set; }
        public string? AmbiguityReason { get; set; }
    }

    public class HeaderAnalysisReport
    {
        public List<SchemaMatchResult> Matches { get; set; } = new();
        public List<string> UnmappedHeaders { get; set; } = new();
        public List<string> MissingRequiredFields { get; set; } = new();
    }

    public class ValueMatchResult
    {
        public string EntityScope { get; set; } = string.Empty;
        public string FieldKey { get; set; } = string.Empty;
        public string RawValue { get; set; } = string.Empty;
        public string? CanonicalValue { get; set; }
        public string? DisplayLabel { get; set; }
        public string? MatchedTag { get; set; }
        public double Confidence { get; set; }
        public string MatchTier { get; set; } = "Unmapped"; // Tier1_Exact, Tier2_Token, Tier3_Fuzzy, Unmapped
        public bool IsMatched { get; set; }
    }

    public interface IExcelSchemaResolverService
    {
        string NormalizeHeader(string? header);

        string NormalizeValueToken(string? rawValue);

        Task<Dictionary<string, int>> ResolveColumnMappingsAsync(
            IEnumerable<string> headers,
            string entityScope = "Passenger",
            double minimumConfidence = 0.80);

        Task<HeaderAnalysisReport> AnalyzeHeadersAsync(
            IEnumerable<string> headers,
            string entityScope = "Passenger");

        Task<bool> LearnTagAsync(
            string targetFieldKey,
            string newTag,
            string entityScope = "Passenger",
            string source = "AiLearned");

        Task<List<ExcelFieldDefinition>> GetDefinitionsWithTagsAsync(string? entityScope = null);

        Task<ExcelFieldTag?> AddTagAsync(int definitionId, string tag, string source = "AdminConfigured");

        Task<bool> DeleteTagAsync(int tagId);

        // Field Value Tagging & Canonical Value Resolution
        Task<ValueMatchResult> ResolveCellValueAsync(
            string entityScope,
            string fieldKey,
            string? rawValue,
            double minimumConfidence = 0.80);

        string? TryResolveCanonicalValue(
            string entityScope,
            string fieldKey,
            string? rawValue,
            double minimumConfidence = 0.80);

        Task<List<ValueMatchResult>> TestValueMappingsAsync(
            string entityScope,
            string fieldKey,
            IEnumerable<string> rawValues,
            double minimumConfidence = 0.80);

        Task<List<ExcelFieldAllowedValue>> GetAllowedValuesWithTagsAsync(
            string entityScope,
            string fieldKey);

        Task<ExcelFieldValueTag?> AddValueTagAsync(
            int allowedValueId,
            string tag,
            bool? exactOnly = null,
            string source = "AdminConfigured");

        Task<bool> LearnValueTagAsync(
            string entityScope,
            string fieldKey,
            string canonicalValue,
            string newTag,
            string source = "AiLearned");

        Task<bool> DeleteValueTagAsync(int valueTagId);

        Task EnsureTaxonomySeededAsync();
    }
}
