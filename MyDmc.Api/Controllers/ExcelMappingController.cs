using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyDmc.Api.Models;
using MyDmc.Api.Services;

namespace MyDmc.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ExcelMappingController : ControllerBase
    {
        private readonly IExcelSchemaResolverService _schemaResolver;

        public ExcelMappingController(IExcelSchemaResolverService schemaResolver)
        {
            _schemaResolver = schemaResolver;
        }

        [HttpGet("definitions")]
        public async Task<IActionResult> GetDefinitions([FromQuery] string? scope = null)
        {
            var defs = await _schemaResolver.GetDefinitionsWithTagsAsync(scope);
            return Ok(defs);
        }

        [HttpPost("tags")]
        public async Task<IActionResult> AddTag([FromBody] AddTagRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Tag))
            {
                return BadRequest(new { message = "Tag is required" });
            }

            var created = await _schemaResolver.AddTagAsync(request.DefinitionId, request.Tag.Trim(), request.Source ?? "AdminConfigured");
            if (created == null)
            {
                return NotFound(new { message = "Definition not found or invalid" });
            }

            return Ok(created);
        }

        [HttpDelete("tags/{id:int}")]
        public async Task<IActionResult> DeleteTag(int id)
        {
            bool success = await _schemaResolver.DeleteTagAsync(id);
            if (!success)
            {
                return NotFound(new { message = "Tag not found" });
            }

            return Ok(new { success = true, deletedId = id });
        }

        [HttpPost("test-headers")]
        public async Task<IActionResult> TestHeaders([FromBody] TestHeadersRequest request)
        {
            if (request == null || request.Headers == null || request.Headers.Count == 0)
            {
                return BadRequest(new { message = "Headers list is required" });
            }

            string scope = request.EntityScope ?? "Passenger";
            var analysis = await _schemaResolver.AnalyzeHeadersAsync(request.Headers, scope);
            var mappings = await _schemaResolver.ResolveColumnMappingsAsync(request.Headers, scope);

            return Ok(new
            {
                analysis,
                mappings
            });
        }

        [HttpPost("learn-tag")]
        public async Task<IActionResult> LearnTag([FromBody] LearnTagRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.TargetFieldKey) || string.IsNullOrWhiteSpace(request.NewTag))
            {
                return BadRequest(new { message = "TargetFieldKey and NewTag are required" });
            }

            string scope = request.EntityScope ?? "Passenger";
            bool success = await _schemaResolver.LearnTagAsync(request.TargetFieldKey, request.NewTag, scope, "AiLearned");

            return Ok(new { success, targetFieldKey = request.TargetFieldKey, newTag = request.NewTag });
        }

        // =====================================================================
        // FIELD VALUE TAGGING ENDPOINTS
        // =====================================================================

        [HttpGet("values")]
        public async Task<IActionResult> GetAllowedValues(
            [FromQuery] string scope = "Passenger",
            [FromQuery] string fieldKey = "PaxType")
        {
            var values = await _schemaResolver.GetAllowedValuesWithTagsAsync(scope, fieldKey);
            return Ok(values);
        }

        [HttpPost("value-tags")]
        public async Task<IActionResult> AddValueTag([FromBody] AddValueTagRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Tag))
            {
                return BadRequest(new { message = "Tag is required" });
            }

            var created = await _schemaResolver.AddValueTagAsync(
                request.AllowedValueId,
                request.Tag.Trim(),
                request.ExactOnly,
                request.Source ?? "AdminConfigured");

            if (created == null)
            {
                return NotFound(new { message = "AllowedValue not found or invalid" });
            }

            return Ok(created);
        }

        [HttpDelete("value-tags/{id:int}")]
        public async Task<IActionResult> DeleteValueTag(int id)
        {
            bool success = await _schemaResolver.DeleteValueTagAsync(id);
            if (!success)
            {
                return NotFound(new { message = "Value tag not found" });
            }

            return Ok(new { success = true, deletedId = id });
        }

        [HttpPost("test-values")]
        public async Task<IActionResult> TestValues([FromBody] TestValuesRequest request)
        {
            if (request == null || request.Values == null || string.IsNullOrWhiteSpace(request.FieldKey))
            {
                return BadRequest(new { message = "FieldKey and Values list are required" });
            }

            string scope = request.EntityScope ?? "Passenger";
            double minConfidence = request.MinimumConfidence ?? 0.80;
            var results = await _schemaResolver.TestValueMappingsAsync(scope, request.FieldKey, request.Values, minConfidence);

            return Ok(new
            {
                entityScope = scope,
                fieldKey = request.FieldKey,
                results
            });
        }

        [HttpPost("learn-value-tag")]
        public async Task<IActionResult> LearnValueTag([FromBody] LearnValueTagRequest request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.FieldKey) ||
                string.IsNullOrWhiteSpace(request.CanonicalValue) ||
                string.IsNullOrWhiteSpace(request.NewTag))
            {
                return BadRequest(new { message = "FieldKey, CanonicalValue, and NewTag are required" });
            }

            string scope = request.EntityScope ?? "Passenger";
            bool success = await _schemaResolver.LearnValueTagAsync(
                scope,
                request.FieldKey.Trim(),
                request.CanonicalValue.Trim(),
                request.NewTag.Trim(),
                request.Source ?? "AiLearned");

            if (!success)
            {
                return NotFound(new { message = "Field definition or canonical value not found" });
            }

            return Ok(new
            {
                success = true,
                entityScope = scope,
                fieldKey = request.FieldKey,
                canonicalValue = request.CanonicalValue,
                newTag = request.NewTag
            });
        }
    }

    public class AddTagRequest
    {
        public int DefinitionId { get; set; }
        public string Tag { get; set; } = string.Empty;
        public string? Source { get; set; }
    }

    public class TestHeadersRequest
    {
        public List<string> Headers { get; set; } = new();
        public string? EntityScope { get; set; }
    }

    public class LearnTagRequest
    {
        public string TargetFieldKey { get; set; } = string.Empty;
        public string NewTag { get; set; } = string.Empty;
        public string? EntityScope { get; set; }
    }

    public class AddValueTagRequest
    {
        public int AllowedValueId { get; set; }
        public string Tag { get; set; } = string.Empty;
        public bool? ExactOnly { get; set; }
        public string? Source { get; set; }
    }

    public class TestValuesRequest
    {
        public string? EntityScope { get; set; } = "Passenger";
        public string FieldKey { get; set; } = string.Empty;
        public List<string> Values { get; set; } = new();
        public double? MinimumConfidence { get; set; }
    }

    public class LearnValueTagRequest
    {
        public string? EntityScope { get; set; } = "Passenger";
        public string FieldKey { get; set; } = string.Empty;
        public string CanonicalValue { get; set; } = string.Empty;
        public string NewTag { get; set; } = string.Empty;
        public string? Source { get; set; }
    }
}
