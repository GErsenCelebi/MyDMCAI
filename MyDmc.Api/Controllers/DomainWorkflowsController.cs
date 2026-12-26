using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;
using MyDmc.Api.Services.Platform;
using MyDmc.Api.Services.Workflows;
using MyDmc.Common.Security;

namespace MyDmc.Api.Controllers
{
    public sealed record ServiceCalcRequest(string CategoryCode, int Pax, int Rooms, int Nights, int Days, decimal UnitRate);
    public sealed record ItineraryPreviewRequest(int Pax, int Nights, int StarTier = 4);
    public sealed record ValidateCustomFieldsRequest(string? CustomFieldsJson);
    public sealed record CreateCatalogItemRequest(string CatalogKey, string ItemCode, string Label, int SortOrder = 0, string? MetadataJson = null);

    [Route("api")]
    [ApiController]
    public class DomainWorkflowsController : ControllerBase
    {
        private readonly MyDmcDbContext _db;
        private readonly ITenantContext _tenantContext;
        private readonly IServiceMapPricingEngine _serviceMap;
        private readonly IItineraryWorkflowEngine _itinerary;
        private readonly IMetadataDynamicSchemaEngine _metadata;
        private readonly ITenantConfigurationComposer _composer;

        public DomainWorkflowsController(
            MyDmcDbContext db,
            ITenantContext tenantContext,
            IServiceMapPricingEngine serviceMap,
            IItineraryWorkflowEngine itinerary,
            IMetadataDynamicSchemaEngine metadata,
            ITenantConfigurationComposer composer)
        {
            _db = db;
            _tenantContext = tenantContext;
            _serviceMap = serviceMap;
            _itinerary = itinerary;
            _metadata = metadata;
            _composer = composer;
        }

        [HttpPost("workflows/service-maps/calculate")]
        public async Task<IActionResult> CalculateService([FromBody] ServiceCalcRequest req, CancellationToken ct)
        {
            var result = await _serviceMap.CalculateServicePriceAsync(
                _tenantContext.TenantId, req.CategoryCode, req.Pax, req.Rooms, req.Nights, req.Days, req.UnitRate, ct);
            return Ok(result);
        }

        [HttpPost("workflows/itinerary/preview")]
        public async Task<IActionResult> PreviewItinerary([FromBody] ItineraryPreviewRequest req, CancellationToken ct)
        {
            var result = await _itinerary.PreviewItineraryRulesAsync(_tenantContext.TenantId, req.Pax, req.Nights, req.StarTier, ct);
            return Ok(result);
        }

        [HttpGet("metadata/schema")]
        public async Task<IActionResult> GetMetadataSchema(CancellationToken ct)
        {
            var cfg = await _composer.GetEffectiveConfigAsync(_tenantContext.TenantId, "Metadata", ct);
            return Content(cfg.EffectiveJson, "application/json");
        }

        [HttpPost("metadata/validate/{entityType}")]
        public async Task<IActionResult> ValidateCustomFields(string entityType, [FromBody] ValidateCustomFieldsRequest req, CancellationToken ct)
        {
            var res = await _metadata.ValidateCustomFieldsAsync(_tenantContext.TenantId, entityType, req.CustomFieldsJson, ct);
            return res.Valid ? Ok(res) : BadRequest(res);
        }

        [HttpGet("metadata/catalogs")]
        public async Task<IActionResult> ListAllCatalogs(CancellationToken ct)
        {
            var items = await _db.TenantCatalogItems.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.CatalogKey).ThenBy(c => c.SortOrder).ThenBy(c => c.Label)
                .ToListAsync(ct);
            return Ok(items);
        }

        [HttpGet("metadata/catalogs/{catalogKey}")]
        public async Task<IActionResult> ListCatalog(string catalogKey, CancellationToken ct)
        {
            var items = await _db.TenantCatalogItems.AsNoTracking()
                .Where(c => c.CatalogKey.ToLower() == catalogKey.ToLower() && c.IsActive)
                .OrderBy(c => c.SortOrder).ThenBy(c => c.Label)
                .ToListAsync(ct);
            return Ok(items);
        }

        [HttpPost("metadata/catalogs")]
        public async Task<IActionResult> CreateCatalogItem([FromBody] CreateCatalogItemRequest req, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(req.CatalogKey) || string.IsNullOrWhiteSpace(req.ItemCode) || string.IsNullOrWhiteSpace(req.Label))
                return BadRequest(new { error = "CatalogKey, ItemCode, and Label are required." });

            var item = new TenantCatalogItem
            {
                TenantId = _tenantContext.TenantId,
                CatalogKey = req.CatalogKey.Trim(),
                ItemCode = req.ItemCode.Trim().ToUpperInvariant(),
                Label = req.Label.Trim(),
                SortOrder = req.SortOrder,
                MetadataJson = req.MetadataJson,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };
            _db.TenantCatalogItems.Add(item);
            await _db.SaveChangesAsync(ct);
            return Ok(item);
        }

        [HttpDelete("metadata/catalogs/{id:int}")]
        public async Task<IActionResult> DeleteCatalogItem(int id, CancellationToken ct)
        {
            var item = await _db.TenantCatalogItems.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (item == null) return NotFound();
            _db.TenantCatalogItems.Remove(item);
            await _db.SaveChangesAsync(ct);
            return NoContent();
        }
    }
}
