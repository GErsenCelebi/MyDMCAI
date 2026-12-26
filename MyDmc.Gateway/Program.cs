using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Rewrite;
using MyDmc.Common.Security;
using MyDmc.Gateway.Extensions;
using MyDmc.Gateway.Middleware;

var builder = WebApplication.CreateBuilder(args);

// Support 52 MB uploads for multi-tour Excel workbooks, AI inquiry documents & TourAttachments
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = 54_525_952; // 52 MB
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IMyDmcTokenValidator, MyDmcHmacTokenValidator>();
builder.Services.AddScoped<ICurrentUserContext, CurrentUserContext>();

// CORS explicitly exposing all 30-day retention headers, gateway telemetry & attachment filenames (GAP-08, GAP-13)
builder.Services.AddCors(options =>
{
    options.AddPolicy("GatewayCors", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader()
              .WithExposedHeaders(
                  "X-Archived-Count",
                  "X-Archived-Completed-Count",
                  "X-Archived-Cancelled-Count",
                  "X-Archive-Cutoff-Days",
                  MyDmcGatewayHeaders.CorrelationId,
                  MyDmcGatewayHeaders.GatewayProxy,
                  "Content-Disposition");
    });
});

// Generous operational FixedWindowLimiter (600 req/min so automated QA suites never false-trip)
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("OperationalApi", httpContext =>
    {
        var partitionKey = httpContext.Request.Headers[MyDmcGatewayHeaders.UserEmail].FirstOrDefault()
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 600,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 20,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true
        });
    });

    options.AddPolicy("TelemetryHeartbeat", httpContext =>
    {
        var partitionKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "telemetry";
        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 1200,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 30,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true
        });
    });
});

// Configure YARP Reverse Proxy covering all 37 controllers & SPA routes
builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseCors("GatewayCors");
app.UseRateLimiter();
app.UseMiddleware<GatewayAuthMiddleware>();

// Optional local static SPA serving if MyDmc.Gateway hosts wwwroot directly on IIS
var serveLocalSpa = builder.Configuration.GetValue<bool>("Gateway:ServeLocalStaticSpa", false);
if (serveLocalSpa && !string.IsNullOrWhiteSpace(app.Environment.WebRootPath) && Directory.Exists(app.Environment.WebRootPath))
{
    var rewriteOptions = new RewriteOptions().AddNextJs16StaticRewrites();
    app.UseRewriter(rewriteOptions);
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

// Health check endpoint (whitelisted in GatewayAuthMiddleware)
app.MapGet("/gateway/health", (IConfiguration config) =>
{
    var downstream = config["ReverseProxy:Clusters:uno-api-standard:Destinations:primary:Address"]
        ?? "http://localhost:8001/";

    return Results.Ok(new
    {
        status = "Healthy",
        service = "MyDmc.Gateway",
        yarp = true,
        downstream,
        timestampUtc = DateTime.UtcNow
    });
});

app.MapReverseProxy();

app.Run();

namespace MyDmc.Gateway
{
    public sealed class GatewayMarker { }
}
