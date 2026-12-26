using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MyDmc.Api.Services.Platform;

namespace MyDmc.Api.Services.Workflows
{
    public sealed record MetadataValidationResult(bool Valid, IReadOnlyList<string> Errors);

    public interface IMetadataDynamicSchemaEngine
    {
        Task<MetadataValidationResult> ValidateCustomFieldsAsync(int tenantId, string entityType, string? customFieldsJson, CancellationToken ct = default);
        Task<Dictionary<string, string>> ResolveExcelHeaderAliasesAsync(int tenantId, CancellationToken ct = default);
    }

    public class MetadataDynamicSchemaEngine : IMetadataDynamicSchemaEngine
    {
        private readonly ITenantConfigurationComposer _composer;

        public MetadataDynamicSchemaEngine(ITenantConfigurationComposer composer)
        {
            _composer = composer;
        }

        public async Task<MetadataValidationResult> ValidateCustomFieldsAsync(
            int tenantId, string entityType, string? customFieldsJson, CancellationToken ct = default)
        {
            var errors = new List<string>();
            var cfg = await _composer.GetEffectiveConfigAsync(tenantId, "Metadata", ct);
            using var schemaDoc = JsonDocument.Parse(cfg.EffectiveJson);

            if (!schemaDoc.RootElement.TryGetProperty("customFields", out var cfRoot) ||
                !cfRoot.TryGetProperty(entityType, out var fieldsArr) ||
                fieldsArr.ValueKind != JsonValueKind.Array ||
                fieldsArr.GetArrayLength() == 0)
            {
                return new MetadataValidationResult(true, errors);
            }

            Dictionary<string, JsonElement> values = new(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(customFieldsJson))
            {
                try
                {
                    using var valDoc = JsonDocument.Parse(customFieldsJson);
                    if (valDoc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in valDoc.RootElement.EnumerateObject())
                        {
                            values[prop.Name] = prop.Value.Clone();
                        }
                    }
                }
                catch (JsonException ex)
                {
                    return new MetadataValidationResult(false, new[] { $"Invalid customFieldsJson: {ex.Message}" });
                }
            }

            foreach (var f in fieldsArr.EnumerateArray())
            {
                var key = f.TryGetProperty("key", out var kp) ? kp.GetString() ?? "" : "";
                var required = f.TryGetProperty("required", out var rp) && rp.GetBoolean();
                var dataType = f.TryGetProperty("dataType", out var dt) ? (dt.GetString() ?? "string").ToLowerInvariant() : "string";
                var pattern = f.TryGetProperty("regex", out var rgx) ? rgx.GetString() : null;

                var hasVal = values.TryGetValue(key, out var val) && val.ValueKind != JsonValueKind.Null &&
                             !(val.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(val.GetString()));

                if (required && !hasVal)
                {
                    errors.Add($"Custom field '{key}' is required for {entityType}.");
                    continue;
                }
                if (!hasVal) continue;

                if (dataType == "number" && val.ValueKind != JsonValueKind.Number)
                    errors.Add($"Custom field '{key}' must be a number.");
                else if (dataType == "boolean" && val.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    errors.Add($"Custom field '{key}' must be a boolean.");
                else if (!string.IsNullOrWhiteSpace(pattern) && val.ValueKind == JsonValueKind.String)
                {
                    if (!Regex.IsMatch(val.GetString() ?? "", pattern))
                        errors.Add($"Custom field '{key}' does not match required format '{pattern}'.");
                }
            }

            return new MetadataValidationResult(errors.Count == 0, errors);
        }

        public async Task<Dictionary<string, string>> ResolveExcelHeaderAliasesAsync(int tenantId, CancellationToken ct = default)
        {
            var cfg = await _composer.GetEffectiveConfigAsync(tenantId, "Metadata", ct);
            using var doc = JsonDocument.Parse(cfg.EffectiveJson);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (doc.RootElement.TryGetProperty("excelImportHeaderAliases", out var aliases) && aliases.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in aliases.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(prop.Value.GetString()))
                        map[prop.Name] = prop.Value.GetString()!;
                }
            }
            return map;
        }
    }
}
