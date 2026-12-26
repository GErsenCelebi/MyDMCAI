using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using MyDmc.Api.Services.Platform;
using MyDmc.Common.Security;

namespace MyDmc.Api.Filters
{
    /// <summary>
    /// Declarative capability gate (Sprint M3 — #12).
    /// Returns HTTP 403 FeatureNotEntitled when the active tenant lacks the required capability.
    /// Gracefully allows bare unit tests where ITenantCapabilityService is not registered in DI.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class RequiresCapabilityAttribute : Attribute, IAsyncActionFilter
    {
        public string CapabilityKey { get; }

        public RequiresCapabilityAttribute(string capabilityKey)
        {
            CapabilityKey = capabilityKey;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var services = context.HttpContext?.RequestServices;
            var capService = services?.GetService<ITenantCapabilityService>();
            var tenantCtx = services?.GetService<ITenantContext>();

            if (capService == null || tenantCtx == null)
            {
                await next();
                return;
            }

            var role = context.HttpContext?.Request?.Headers["X-User-Role"].FirstOrDefault();
            var allowed = await capService.IsEnabledAsync(tenantCtx.TenantId, CapabilityKey, role);
            if (!allowed)
            {
                context.Result = new ObjectResult(new
                {
                    code = "FeatureNotEntitled",
                    capability = CapabilityKey,
                    tenantId = tenantCtx.TenantId,
                    error = $"Capability '{CapabilityKey}' is not enabled for your subscription plan or workspace."
                })
                {
                    StatusCode = 403
                };
                return;
            }

            await next();
        }
    }
}
