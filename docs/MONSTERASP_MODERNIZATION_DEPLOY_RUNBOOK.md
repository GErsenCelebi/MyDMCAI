# MonsterASP IIS Modernization Deployment Runbook (`feature/modernization`)

**Issue:** `#126` | **Target Runtime:** `.NET 10.0` + `Next.js 16.2.9` Static Export  
**MonsterASP Production Site:** `site84253` (`http://uno-dmc.cz/`) | **Database:** `db63111`

---

## 1. Non-Negotiable MonsterASP & WebDeploy Safety Guardrails

1. **Zero Data-Loss Additive SQL Only:** Every schema change in [20261130_Modernization_Additive_Migration.sql](sql/20261130_Modernization_Additive_Migration.sql) is guarded by `IF NOT EXISTS` / `COL_LENGTH(...) IS NULL`. Zero `DROP TABLE`, `DROP COLUMN`, or destructive `DELETE` statements.
2. **Site-Root WebDeploy Path:** `<DeployIisAppPath>` MUST remain `site84253` (NEVER `site84253/wwwroot`, which nests binaries and leaves stale APIs running).
3. **SSL Rotation Resilience:** Both `.pubxml` profiles (`MonsterASP_Modernized.pubxml` and `MonsterASP_Gateway.pubxml`) enforce `<AllowUntrustedCertificate>true</AllowUntrustedCertificate>`.
4. **MSBuild SPA Pipeline Integrity:** `<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>` and single-execution `BeforeTargets="BeforeBuild;ComputeFilesToPublish"` prevent `MSB4006` circular dependencies and `.NET Compression` hash crashes.

---

## 2. Pre-Deployment Verification Checklist

```powershell
# 1. Verify full solution builds cleanly (backend + Uno.Common.Security + Uno.Gateway)
dotnet build "C:\Ersen\Projects_2025\Uno_ERP\Uno_ERP.sln" -c Release -p:BuildUnoCrmOnBuild=false

# 2. Run complete xUnit suite (44 baseline + Modernization tests)
dotnet test "C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API.Tests\Uno_API.Tests.csproj" -p:BuildUnoCrmOnBuild=false --verbosity normal

# 3. Verify Uno_CRM static export (when releasing SPA updates)
# Executed automatically by MSBuild when -p:BuildUnoCrmOnBuild=true during publish
```

---

## 3. Step-by-Step MonsterASP Release Procedure

### Step 1 — Execute Additive SQL Migration (Zero Downtime)
Run [docs/sql/20261130_Modernization_Additive_Migration.sql](sql/20261130_Modernization_Additive_Migration.sql) against `db63111` via SSMS / `sqlcmd`:
- Creates `[dbo].[Uno_DistributedCache]`, `[dbo].[TourFinancialLedgers]`, `[dbo].[InvoiceLines]`, `[dbo].[CashflowMilestones]`, `[dbo].[DomainEventOutboxMessages]`.
- Adds nullable/defaulted columns to `[dbo].[FeatureFlags]`, `[dbo].[Tours]`, and `[dbo].[Invoices]`.
- Seeds the 6 Modernization feature flags in safe rollout defaults (`UseYarpApiGateway=0`, `RateHawkLiveHardBooking=0`, `PohodaMServerDirectSync=0`, `ModularFrontendCrud=0`, `AiCopilotV2Engine=1`, `SqlServerDistributedCache=1`) while keeping all 12 Production `29112026` flags enabled (`1`).

*(Note: `Uno_API` also executes the exact same idempotent patches on startup as a safety net.)*

### Step 2 — Publish Modernized `Uno_API` (+ `wwwroot` SPA + 515-Item AI KB)
```powershell
dotnet publish "C:\Ersen\Projects_2025\Uno_ERP\Uno_API\Uno_API\Uno_API.csproj" `
  -c Release `
  /p:PublishProfile=MonsterASP_Modernized `
  /p:Password="<MONSTERASP_DEPLOY_PASSWORD>"
```
Verify:
- `GET /api/featureflags` returns exact 12 `Release29112026` flags in `items`/`flags` + 6 `Modernization` flags in `modernizationItems`/`modernizationFlags` + 18 in `allItems`/`allFlags`.
- `GET /api/aiknowledgeitems` returns `>= 495` (515 baseline) items.
- `GET /api/debug-env` returns `401` anonymous, `403` for Manager/TourAdmin/Guide, `200` for Administrator.
- `POST /api/invoices/backfill-lines` (optional one-time Admin call) backfills strongly-typed `[InvoiceLines]` from legacy `LinesJson` without altering `LinesJson`.

### Step 3 — Publish `Uno.Gateway` (YARP Edge Proxy — Optional Dedicated Site / Sidecar)
Update `ReverseProxy:Clusters:*:Destinations:primary:Address` and `Gateway:ClusterSecret` in `Uno.Gateway\appsettings.Production.json` to match the downstream `Uno_API` URL and shared secret, then publish:
```powershell
dotnet publish "C:\Ersen\Projects_2025\Uno_ERP\Uno.Gateway\Uno.Gateway.csproj" `
  -c Release `
  /p:PublishProfile=MonsterASP_Gateway `
  /p:Password="<MONSTERASP_GATEWAY_DEPLOY_PASSWORD>"
```
Verify:
- `GET http://<gateway-host>/gateway/health` -> HTTP `200` `{ "status": "Healthy", "service": "Uno.Gateway", "yarp": true }`.
- Response headers include `X-Gateway-Proxy: Uno.Gateway/1.0` and `X-Correlation-Id`.
- `GET http://<gateway-host>/api/tours?includeArchived=false&maxCompletedAgeDays=30` exposes all 4 `X-Archived-*` headers.

### Step 4 — Gradual Feature Flag Rollout (Zero Redeploy)
Use Master Data → **Feature Flags** (Admin-only) or `PUT /api/featureflags/{key}`:
1. Verify `SqlServerDistributedCache = true` and `AiCopilotV2Engine = true`.
2. Optionally scope `ModularFrontendCrud` to `"Administrator"` via `allowedRoles: "Administrator"` for pilot validation before enabling globally.
3. Enable `UseYarpApiGateway = true` only after Gateway smoke verification passes 100%.
4. Keep `RateHawkLiveHardBooking = false` and `PohodaMServerDirectSync = false` until commercial credentials & mServer port 3880 firewall rules are signed off by Finance/Ops.

---

## 4. Instant Rollback Procedure

1. **Feature Flag Kill-Switch (< 5 seconds):** Toggle any Modernization flag (`UseYarpApiGateway`, `ModularFrontendCrud`, `AiCopilotV2Engine`, `SqlServerDistributedCache`) to `false` via `PUT /api/featureflags/{key}`. All changes are logged to `[AuditLogs]`.
2. **Binary Rollback (< 2 minutes):** Re-publish commit `7eb5828` (`release/prod_20261129`). Because all Modernization SQL changes are 100% additive with safe defaults, `7eb5828` runs immediately against the migrated database with zero schema rollback required.
