# MyDMC.ai — Multi-Tenant Onboarding, Unique Login Pages, Dynamic Smart Agent, Logo-Only Header & Demo Tenant Plan

**Prepared for:** `@NebukadnezzarTeam` (Platform, ERP, UI & QA) & `@Enterprise-DAI` (`@01-AI_team` — Multi-Tenant AI, Prompt Hydration & Zero-Bleed RAG)  
**Target Solution:** `C:\Ersen\AIProjects_2026\MyDMCAI` (`MyDmc.Api` + `MyDmc.Web`)  
**Status:** Published to GitHub (**Sprint M10 — 45 SP**) · [Milestone #10](https://github.com/GErsenCelebi/MyDMCAI/milestone/10) · [Project #12 (`67` total items)](https://github.com/users/GErsenCelebi/projects/12/views/1)  
**Founding Baseline:** `Uno DMC Czechia` (`Tenant #001` — Day-1 operational parity preserved; logo-only top-right header applied)

> [!IMPORTANT]
> **Confirmed Decisions & GitHub Traceability ([Sprint M10](https://github.com/GErsenCelebi/MyDMCAI/milestone/10))**
> 1. **GitHub First (Traceable Backlog):** Published as [`[EPIC-M10]` `#58`](https://github.com/GErsenCelebi/MyDMCAI/issues/58) + 9 child stories [`#59`–`#67`](https://github.com/GErsenCelebi/MyDMCAI/issues?q=milestone%3A%22Sprint+M10%22) (**45 SP**, all `Ready` on [Project #12](https://github.com/users/GErsenCelebi/projects/12/views/1)).
> 2. **SuperAdmin Promotion & Login URL:** `gersencelebi@gmail.com` will be promoted to `SuperAdmin` (password configured strictly locally via `Platform:SuperAdminPassword` in gitignored `appsettings.Local.json` / user-secrets — **never** committed to this public repo).
>    - **SuperAdmin Login URL (Single-Host API + SPA):** `http://localhost:8101/platform/login`
>    - **SuperAdmin Login URL (Next.js Dev Server):** `http://localhost:8100/platform/login`
> 3. **Logo-Only Top-Right Header Applied to UNO DMC Too:** `"MyDMC.ai"` and all adjacent brand text are removed across **all tenants including `Uno DMC` (`Tenant #001`)**.
> 4. **Dedicated Local Ports (Preserving Legacy `Uno_ERP` on `8000`):** Legacy `Uno_ERP` stays untouched on `8000`/`8001`. `MyDMCAI` runs on **`8100`** (`MyDmc.Web` Next.js dev), **`8101`** (`MyDmc.Api` HTTP + Single-Host SPA), and **`8102`** (`MyDmc.Api` HTTPS).

### Sprint M10 GitHub Traceability Table
| Issue | Workstream | Team | Priority / Size / SP |
| :--- | :--- | :--- | :---: |
| [`#58`](https://github.com/GErsenCelebi/MyDMCAI/issues/58) `[EPIC-M10]` | Master Epic (All Workstreams) | `@NebukadnezzarTeam` + `@Enterprise-DAI` | `P0` · `XL` · `45 SP` |
| [`#59`](https://github.com/GErsenCelebi/MyDMCAI/issues/59) `M10-BE-01` | WS-A (`+ Add New Org` & Logo APIs) | `@NebukadnezzarTeam` | `P0` · `S` · `5 SP` |
| [`#60`](https://github.com/GErsenCelebi/MyDMCAI/issues/60) `M10-FE-01` | WS-A (`+ Add New Org` & Logo UI) | `@NebukadnezzarTeam` | `P0` · `S` · `5 SP` |
| [`#61`](https://github.com/GErsenCelebi/MyDMCAI/issues/61) `M10-BE-02` | WS-B (`/{slug}/login` & `by-slug` API) | `@NebukadnezzarTeam` | `P0` · `S` · `4 SP` |
| [`#62`](https://github.com/GErsenCelebi/MyDMCAI/issues/62) `M10-FE-02` | WS-B (Branded Login UI & `/platform/login`) | `@NebukadnezzarTeam` | `P0` · `S` · `5 SP` |
| [`#63`](https://github.com/GErsenCelebi/MyDMCAI/issues/63) `M10-AI-01` | WS-C (AI Persona Hydration & Zero-Bleed) | `@Enterprise-DAI` | `P0` · `S` · `4 SP` |
| [`#64`](https://github.com/GErsenCelebi/MyDMCAI/issues/64) `M10-FE-03` | WS-C/D (Dynamic Agent Drawer + Top-Right Logo-Only Header) | `@NebukadnezzarTeam` | `P0` · `M` · `7 SP` |
| [`#65`](https://github.com/GErsenCelebi/MyDMCAI/issues/65) `M10-BE-03` | WS-E (`demo-dmc`: 4 Projects, 22 Tours, 8 KB Docs) | `@NebukadnezzarTeam` + `@Enterprise-DAI` | `P1` · `M` · `7 SP` |
| [`#66`](https://github.com/GErsenCelebi/MyDMCAI/issues/66) `M10-INFRA-01` | WS-Port (Local Ports `8100`/`8101`/`8102` vs Legacy `8000`) | `@NebukadnezzarTeam` | `P0` · `S` · `3 SP` |
| [`#67`](https://github.com/GErsenCelebi/MyDMCAI/issues/67) `M10-QA-01` | WS-F (xUnit + Playwright E2E `TC-MT-01..12`) | `@NebukadnezzarTeam` + `@Enterprise-DAI` | `P0` · `S` · `5 SP` |

> [!NOTE]
> **Direct Answer — *"How do I add another tenant right now?"***  
> The **4-step provisioning wizard already exists** at `/platform/tenants` (`MyDmc.Web/src/app/platform/tenants/page.tsx`) backed by `POST /api/platform/tenants/provision` (`PlatformTenantsController.cs` + `TenantOnboardingOrchestrator.cs`).  
> However, **`Sidebar.tsx:430` hides the `Platform Tenants` link unless `user.role === 'SuperAdmin'`** — your screenshot shows you signed in as `ADMINISTRATOR` on `/settings/organization`, where no `"Add New Organization"` button is exposed yet. Sprint M10 fixes that visibility gap and delivers all confirmed requirements end-to-end.

---

## 1. Executive Summary & Codebase Gap Audit

| # | Requested Capability | Current State (Verified in `MyDMCAI`) | Target State (After This Plan) | Primary Team |
| :-: | :--- | :--- | :--- | :--- |
| **1** | **"Add New Organization" Option** | `/platform/tenants` exists (`Add New DMC Company`), hidden from `Administrator` (`Sidebar.tsx:430`). `/settings/organization` has no create-org CTA. No SuperAdmin logo upload/delete or TenantAdmin logo-remove endpoint. | Prominent **`+ Add New Organization`** CTA on `/settings/organization` (for `SuperAdmin`) & `/platform/tenants`, plus dedicated `/platform/login` SuperAdmin entry, initial logo upload, `Smart Agent` name field, and `Seed Demo Data` toggle in the wizard. | `@NebukadnezzarTeam` |
| **2** | **Unique Login Page per Organization** | `MyDmc.Web/src/app/login/page.tsx` is a single shared `/login` page showing a dropdown of **all** tenants (`/api/tenant/directory`) and hardcoded `MyDMC.ai` branding. `Program.cs:1409` only rewrites `^login/?$`. `AppLayout.tsx:18` checks `pathname === '/login'` only. | Virtual path-prefix routing **`/{tenantSlug}/login`** (e.g., `/uno-dmc/login`, `/abc/login`, `/demo-dmc/login`) and **`/platform/login`** served by the single static Next.js `login.html` — zero tenant dropdown leakage, locked to tenant branding & `jwt.tid`. | `@NebukadnezzarTeam` |
| **3** | **Tenant-Dynamic Smart Agent (`{Tenant} Smart Agent`)** | `MyDmc.Web/src/components/AIChatDrawer.tsx` hardcodes `"Uno Smart Agent"` (`L1226`, `L1236`, `L1274`) and `src="/logo.png"` / `alt="Uno"` (`L1231`, `L1268`, `L1310`). `TenantSchemaPromptHydrator.cs` does not hydrate `assistant_name`. | Dynamic `smartAgentName` persisted in `BrandingJson`: `Uno DMC` → **`Uno Smart Agent`**, `ABC` → **`ABC Smart Agent`**, `Demo DMC` → **`Demo Smart Agent`**, with tenant logo avatar and zero `"Uno"` prompt/response bleed across tenants. | `@NebukadnezzarTeam` + `@Enterprise-DAI` |
| **4** | **Logo-Only Header (Remove `MyDMC.ai` & All Text, Top-Right Logo)** | `Sidebar.tsx:99–122` renders `"MyDMC.ai"` + `tenant.displayName` beside the logo. `settings/organization/page.tsx:169–182` preview hardcodes `MyDMC.ai`. `TenantBootstrapContext.tsx:103–105` appends `— MyDMC.ai` to `document.title`. No top-right logo slot exists in `AppLayout.tsx`. | Remove `"MyDMC.ai"` and all adjacent brand text from Sidebar & app chrome. Render **only the active tenant's logo image** in the **top-right workspace header** inside `AppLayout.tsx` (with clean hover `title` tooltip). | `@NebukadnezzarTeam` |
| **5** | **Interactive Demo Tenant (`demo-dmc`)** | Only `UnoTenant001CutoverSeeder.cs` seeds `Tenant #001` (`uno-dmc`). No pre-populated sandbox tenant exists. | Idempotent **`DemoTenantSeeder.cs`** creates `demo-dmc` (`Demo DMC`, `Demo Smart Agent`, custom logo, 5 role accounts, **4 Projects**, **22 Tours** [5–6 per project], master data, Sprint M9 role tasks, and 8 isolated AI KB docs). | `@NebukadnezzarTeam` + `@Enterprise-DAI` |

---

## 2. Target Multi-Tenant Entry & Branding Flow

```mermaid
flowchart LR
    SA["SuperAdmin\n/platform/login → /platform/tenants\n(+ Add New Organization)"]
    ORG["Tenant Admin\n/settings/organization\n(Logo Upload/Remove, Agent Name)"]
    URL1["/uno-dmc/login"]
    URL2["/abc/login"]
    URL3["/demo-dmc/login"]
    RW["Program.cs RewriteOptions\n^({slug})/login/?$ → login.html\n(Reserved routes excluded)"]
    BOOT["GET /api/tenant/bootstrap/by-slug/{slug}\n(Whitelisted • Public Safe Branding Only\n404 on unknown slug)"]
    AUTH["POST /api/auth/login\n(Email + Password + tenantSlug\nJWT embeds tid + tslug)"]
    APP["AppLayout.tsx\n• Top-Right Logo-Only Header\n• No 'MyDMC.ai' Text Chrome\n• Dynamic '{Tenant} Smart Agent'"]

    SA -->|"Provisions & optionally\nseeds 4 Projects / 22 Tours"| BOOT
    ORG -->|"Updates BrandingJson &\nApp_Data/Tenants/{slug}/branding/"| BOOT
    URL1 & URL2 & URL3 --> RW --> BOOT --> AUTH --> APP
```

---

## 3. Workstream A — "Add New Organization" & Logo Management (`@NebukadnezzarTeam`)

**Estimate:** `10 SP` (`BE: 5 SP` · `FE: 5 SP`)

### 3.1 `[Backend]` API & Provisioning Enhancements
Files:
- `MyDmc.Api/Controllers/PlatformTenantsController.cs`
- `MyDmc.Api/Services/Platform/TenantOnboardingOrchestrator.cs`
- `MyDmc.Api/Controllers/TenantOrganizationController.cs`
- `MyDmc.Api/Controllers/TenantBootstrapController.cs`

Tasks:
1. **SuperAdmin Access & Provisioning UX:**
   - Ensure a deterministic `SuperAdmin` account is seeded in Development/Staging (or configurable via `Platform:SuperAdminEmail` / `Platform:SuperAdminPassword` in `appsettings`). Document the dedicated SuperAdmin login URL **`/platform/login`**.
   - Keep `PlatformTenantsController` strictly gated by `Role == SuperAdmin` (`HTTP 403 SuperAdminRequired` otherwise) — never loosen multi-tenant security for ordinary tenant `Administrator` accounts.
2. **Extend `ProvisionTenantRequest` & `ProvisionTenantResult` (`TenantOnboardingOrchestrator.cs`):**
   - Add optional properties: `SmartAgentName` (string?), `SeedDemoData` (bool).
   - Auto-compute `smartAgentName` via `DeriveDefaultSmartAgentName(displayName)` when omitted (see Workstream C).
   - Return `LoginUrl = $"/{slug}/login"` in `ProvisionTenantResult`.
   - When `SeedDemoData == true`, invoke `DemoTenantSeeder.SeedDemoWorkspaceForTenantAsync(tenant.Id, ...)` inside the provisioning flow.
3. **Complete Logo Upload & Remove Endpoints (Safe `App_Data` Storage):**
   - Storage root: **`App_Data/Tenants/{slug}/branding/logo.{ext}`** (never `wwwroot/`, which Next.js builds wipe).
   - Allowed extensions: `.png`, `.jpg`, `.jpeg`, `.webp`, `.svg` (max `2 MB`, with content-type / magic-byte validation; sanitize or disallow active `<script>` in SVG uploads).
   - **SuperAdmin endpoints (`PlatformTenantsController.cs`):**
     - `POST /api/platform/tenants/{id:int}/logo` — upload/replace logo for any tenant, bump Branding config version, evict `IMemoryCache`.
     - `DELETE /api/platform/tenants/{id:int}/logo` — remove custom logo file, clear `logoUrl` back to default emblem, bump version, evict cache.
   - **TenantAdmin remove endpoint (`TenantOrganizationController.cs`):**
     - `DELETE /api/tenant/organization/logo` — complements existing `POST /api/tenant/organization/logo` (`L188–250`); deletes all `logo.*` files in this tenant's branding jail, resets `BrandingJson.logoUrl`, saves & publishes Branding version, evicts cache.
   - **Note:** Update `GetTenantLogo(slug)` (`TenantBootstrapController.cs:86`) to support `?v={timestamp}` cache-busting cleanly and return `Cache-Control: public, max-age=300` (or `no-cache` when missing).

### 3.2 `[Frontend]` Portal, Wizard & Organization Settings UI
Files:
- `MyDmc.Web/src/components/Sidebar.tsx`
- `MyDmc.Web/src/app/platform/tenants/page.tsx`
- `MyDmc.Web/src/app/settings/organization/page.tsx`

Tasks:
1. **Surface `+ Add New Organization` Clearly:**
   - In `settings/organization/page.tsx`: When `user.role === 'SuperAdmin'`, render a prominent **`+ Add New Organization`** button in the top-right header linking to `/platform/tenants?create=1` (if not `SuperAdmin`, keep hidden or show an informational tooltip explaining SuperAdmin creates new organizations).
   - In `platform/tenants/page.tsx`: Rename `"Add New DMC Company"` (`L167`) → **`Add New Organization`**, and auto-open the wizard when URL contains `?create=1`.
2. **Upgrade the 4-Step Onboarding Wizard (`platform/tenants/page.tsx`):**
   - **Step 1 — Identity, Branding & Login URL:**
     - Display Name, Slug (live preview: **`http://localhost:8001/{slug}/login`**), Legal Name, Custom Domain (optional).
     - **Smart Agent Name** input (auto-populated as e.g. `ABC Smart Agent` when Display Name is `ABC` or `ABC Travel`, editable).
     - **Organization Logo Upload / Remove** dropzone (uploaded via `POST /api/platform/tenants/{id}/logo` right after Step 4 creation, with live preview).
   - **Step 2 & Step 3:** Plan Tier, Feature Matrix preview, Currency, Timezone, Colors, Accounting Adapter.
   - **Step 4 — Admin Account & Sample Data:**
     - Initial Tenant Admin Name / Email / Password.
     - Checkbox: **`Seed Demo Workspace (4 Projects & 22 Tours)`**.
   - **Post-Provision Success Screen:** Shows copyable **Unique Login URL (`/{slug}/login`)**, Tenant Admin email, Smart Agent Name, and **`Open Organization Login`** button.
3. **Tenant Edit Drawer on `/platform/tenants`:**
   - Allow SuperAdmin to upload, replace, or **Remove Logo** for any existing tenant, edit `SmartAgentName`, and copy the tenant's `/{slug}/login` URL directly from the table row.
4. **Upgrade `/settings/organization`:**
   - Add **`Remove Logo`** button beside **`Upload Logo`** (`L141–145`) wired to `DELETE /api/tenant/organization/logo`.
   - Add **`Smart Agent Name`** field (`form.smartAgentName`).
   - Add a read-only **`Unique Organization Login URL`** row (`{origin}/{tenant.slug}/login`) with 1-click **Copy** button.

### 3.3 Atomic Sub-Tasks (`<= 120m` Guardrail)
- [ ] **90m** — `TechLead`: Extend `ProvisionTenantRequest`/`Result`, `DeriveDefaultSmartAgentName()`, and SuperAdmin logo upload/delete endpoints.
- [ ] **80m** — `FSDeveloper`: Add `DELETE /api/tenant/organization/logo`, magic-byte/SVG safety checks, and immediate `IMemoryCache` eviction.
- [ ] **110m** — `FrontendLeadDeveloper`: Upgrade `/platform/tenants` wizard (logo dropzone, Smart Agent Name, `Seed Demo Data`, copyable `/{slug}/login`, row edit drawer) and add `?create=1` trigger.
- [ ] **90m** — `FrontendDesigner`: Update `/settings/organization` with `+ Add New Organization` (SuperAdmin), `Remove Logo`, `Smart Agent Name`, and Unique Login URL copy bar.

---

## 4. Workstream B — Unique Per-Organization Login Pages (`/{tenantSlug}/login`) (`@NebukadnezzarTeam`)

**Estimate:** `9 SP` (`BE: 4 SP` · `FE: 5 SP`)

### 4.1 `[Backend]` Virtual Path Routing & Isolated Public Bootstrap
Files:
- `MyDmc.Api/Program.cs`
- `MyDmc.Api/Controllers/TenantBootstrapController.cs`
- `MyDmc.Api/Controllers/AuthController.cs`
- `MyDmc.Api/Services/MyDmcApiAuthMiddleware.cs`

Tasks:
1. **Virtual Path Rewrite Rules (`Program.cs:1409`):**
   - Keep zero physical subfolders per tenant (supports `<60s` onboarding & single static Next.js build):
     ```csharp
     .AddRewrite(@"^platform/login/?$", "login.html", skipRemainingRules: true)
     .AddRewrite(
         @"^(?!api(?:/|$)|_next(?:/|$)|platform(?:/|$)|settings(?:/|$)|dashboard(?:/|$)|projects(?:/|$)|tours(?:/|$)|guide(?:/|$)|finance(?:/|$)|bookings(?:/|$)|reports(?:/|$)|master-data(?:/|$)|tour-calendar(?:/|$)|audit-logs(?:/|$)|my-dashboard(?:/|$))([a-zA-Z0-9\-_]+)/login/?$",
         "login.html",
         skipRemainingRules: true)
     ```
2. **Slug-Locked Public Bootstrap (`TenantBootstrapController.cs`):**
   - Add whitelisted endpoint: **`GET /api/tenant/bootstrap/by-slug/{slug}`**
   - Returns **only safe public branding** for that single tenant:
     `{ id, slug, displayName, brandName, appTitle, subtitle, logoUrl, primaryColor, accentColor, sidebarBg, smartAgentName, status, isPrimaryDefault }`.
   - Returns **`HTTP 404`** when slug is unknown or `Archived` (never falls back silently to UNO DMC).
   - Returns **`HTTP 423`** metadata flag (`isSuspended: true`) when suspended so the login screen displays a clear notice.
3. **Lock Down `/api/tenant/directory`:**
   - Gate `GET /api/tenant/directory` behind `IsDevelopment() || Role == SuperAdmin` so production customers cannot enumerate other DMCs on the login screen.
4. **Whitelist Public Paths (`MyDmcApiAuthMiddleware.cs`):**
   - Ensure `/api/tenant/bootstrap/by-slug/` and `/api/tenant/logo/` remain anonymously accessible.
5. **Strict Tenant-Scoped Login (`AuthController.cs`):**
   - Verify `POST /api/auth/login` authenticates strictly inside the resolved `TenantId` for the provided `tenantSlug` (or platform scope when `isPlatformLogin == true` on `/platform/login`).
   - Return `tenantSlug` and `smartAgentName` in the login response alongside JWT embedding `tid` + `tslug`.

### 4.2 `[Frontend]` Tenant-Locked Login Page & Logout Redirects
Files:
- `MyDmc.Web/src/components/AppLayout.tsx`
- `MyDmc.Web/src/app/login/page.tsx`
- `MyDmc.Web/src/context/AuthContext.tsx`
- `MyDmc.Web/src/context/TenantBootstrapContext.tsx`

Tasks:
1. **Update `isLoginPage` Guard (`AppLayout.tsx:18`):**
   ```ts
   const isTenantLoginPath = /^\/(?!platform\/login$)[a-zA-Z0-9\-_]+\/login\/?$/.test(pathname || '');
   const isPlatformLoginPath = /^\/platform\/login\/?$/.test(pathname || '');
   const isLoginPage = pathname === '/login' || isPlatformLoginPath || isTenantLoginPath;
   ```
   - On unauthenticated redirect, send users back to `/{lastTenantSlug}/login` if known (or `/platform/login` for SuperAdmin URLs, `/login` fallback).
2. **Branded `/{tenantSlug}/login` Mode (`login/page.tsx`):**
   - Extract `slug` from `window.location.pathname` (`match(/^\/([a-zA-Z0-9\-_]+)\/login\/?$/)`).
   - When `slug` is present:
     - Fetch `GET /api/tenant/bootstrap/by-slug/{slug}`.
     - **Hide the tenant dropdown** (`<select id="tenant-instance-select">`) — workspace is strictly locked to `{slug}`.
     - Remove hardcoded `"MyDMC.ai"` header badge, title, and footer text; render **only the organization's logo** + `Sign in` styled with that tenant's `primaryColor` / `accentColor`.
     - If `404`: show clean **"Organization Not Found"** card (no UNO fallback, no leaked tenant list).
     - Submit `{ email, password, tenantSlug: slug }`.
   - When on `/platform/login`:
     - Show clean **Platform Control Plane Sign In** targeting `SuperAdmin` and redirecting straight to `/platform/tenants`.
   - Legacy host fallback (`/login` on `uno-dmc.cz` or `site84253.siteasp.net`): still resolves `Tenant #001` cleanly for Day-1 UNO invisible cutover.
3. **Logout & Session Expiry:**
   - Persist `last_tenant_slug` on login so clicking **Logout** or hitting token expiry returns the user to their exact `/{tenantSlug}/login` page (never `/login` with a dropdown).

### 4.3 Atomic Sub-Tasks (`<= 120m` Guardrail)
- [ ] **95m** — `FSDeveloper`: Add `Program.cs` path rewrite rules, `GET /api/tenant/bootstrap/by-slug/{slug}`, directory environment gate, and `AuthController` slug-lock enforcement.
- [ ] **105m** — `FrontendLeadDeveloper`: Refactor `AppLayout.tsx` login route matcher, `AuthContext` logout redirects, and `login/page.tsx` tenant-locked / `/platform/login` / 404 states.

---

## 5. Workstream C — Tenant-Dynamic Smart Agent (`{Tenant} Smart Agent`) (`@NebukadnezzarTeam` + `@Enterprise-DAI`)

**Estimate:** `7 SP` (`BE/AI: 4 SP` · `FE: 3 SP`)

### 5.1 Deterministic Naming Rule
```text
DeriveDefaultSmartAgentName(brandOrDisplayName):
  1. Start from explicit branding.smartAgentName if set.
  2. Otherwise strip trailing corporate/industry noise tokens:
     ["DMC", "Czechia", "Travel", "Tours", "International", "Group", "s.r.o.", "Ltd.", "Ltd", "LLC", "Inc.", "GmbH"]
  3. Append " Smart Agent".

Examples:
  • "Uno DMC Czechia" / "Uno DMC"  →  "Uno Smart Agent"
  • "ABC" / "ABC Travel" / "ABC DMC" →  "ABC Smart Agent"
  • "Demo DMC"                     →  "Demo Smart Agent"
```

### 5.2 `[AI/Backend]` `@Enterprise-DAI` Prompt Hydration & Zero-Bleed Persona
Files:
- `MyDmc.Api/Services/Ai/TenantSchemaPromptHydrator.cs`
- `MyDmc.Api/Services/Ai/PlatformAiSkillDispatcher.cs`
- `MyDmc.Api/Controllers/AIChatController.cs`
- `MyDmc.Api/Controllers/MultiTenantAiWorkspaceController.cs`

Tasks:
1. **Hydrate `assistant_name` in `<260-token` YAML (`TenantSchemaPromptHydrator.cs:72–80`):**
   - Extract `smartAgentName` from `Branding` config (falling back to `DeriveDefaultSmartAgentName`).
   - Add line to the cached YAML block: `assistant_name: "{smartAgentName}"`.
   - Confirm `EvictTenantContext(tenantId)` is called whenever `Branding` is saved, logo changes, or `smartAgentName` is updated.
2. **Dynamic System Prompt Persona Across All 7 Shared Skills:**
   - Replace any hardcoded `"Uno"` / `"Uno Smart Agent"` strings in `AIChatController.cs`, `PlatformAiSkillDispatcher.cs`, `CashFlowCopilotService`, and `ItineraryCopilotAgentService` with the active tenant's `smartAgentName` and `displayName`.
   - Allow TenantAdmin/SuperAdmin override of `smartAgentName` inside both `/settings/organization` and `/settings/ai-workspace`.
3. **Zero-Bleed Guard:**
   - Verify `[dbo].[Ai_VectorIndex]` and `AiKnowledgeItems` queries filter strictly by `VisibilityScope = 'PlatformShared' OR TenantId = @ActiveTenantId`, so asking `Demo Smart Agent` or `ABC Smart Agent` about internal policies never returns `"Uno DMC"` SOPs.

### 5.3 `[Frontend]` `@NebukadnezzarTeam` Dynamic Drawer & Avatar
Files:
- `MyDmc.Web/src/context/TenantBootstrapContext.tsx`
- `MyDmc.Web/src/components/AIChatDrawer.tsx`

Tasks:
1. Add `smartAgentName: string` to `TenantBrandingConfig` in `TenantBootstrapContext.tsx` (computed fallback via shared helper matching backend rules).
2. In `AIChatDrawer.tsx`, consume `useTenantBootstrap()`:
   - Replace `aria-label="Open Uno Smart Agent"` (`L1226`) → ``aria-label={`Open ${smartAgentName}`}``.
   - Replace trigger label `Uno Smart Agent ✨` (`L1236`) → `{smartAgentName} ✨`.
   - Replace drawer header `Uno Smart Agent` (`L1274`) → `{smartAgentName}`.
   - Replace all 3 avatar icons (`L1231`, `L1268`, `L1310`) from hardcoded `src="/logo.png"` & `alt="Uno"` → `src={tenantLogoUrl}` & `alt={smartAgentName}` (with graceful `onError` fallback to `/mydmc-logo.svg`).
   - Audit the rest of `AIChatDrawer.tsx` (lines 1–1214 and 1311–2437) for any remaining `"Uno"` / `"UNO"` greeting, placeholder, or tooltip text and parameterize them from `tenant`.

### 5.4 Atomic Sub-Tasks (`<= 120m` Guardrail)
- [ ] **90m** — `@AIEngineer`: Add `assistant_name` hydration in `TenantSchemaPromptHydrator.cs`, wire `smartAgentName` into `PlatformAiSkillDispatcher.cs` & copilot greeting/fallback templates, and confirm cache eviction.
- [ ] **80m** — `FrontendLeadDeveloper`: Wire `useTenantBootstrap()` into `AIChatDrawer.tsx` and `TenantBootstrapContext.tsx`; remove all hardcoded `"Uno Smart Agent"` & `/logo.png` literals.

---

## 6. Workstream D — Logo-Only Minimal Header (Remove `MyDMC.ai` & Text, Logo Top-Right) (`@NebukadnezzarTeam`)

**Estimate:** `4 SP` (`FE: 4 SP`)

> [!NOTE]
> **Design Alignment:** This applies cleanly to **all tenants** (including `Uno DMC` `#001`, `ABC`, and `Demo DMC`): no `"MyDMC.ai"` text and no adjacent company name text in the app chrome — **just the active tenant's logo image placed at the top-right** of the workspace. SuperAdmin `/platform/*` screens may retain a subtle `"Platform Control Plane"` badge on the page heading for operator safety.

### 6.1 Exact UI Changes
Files:
- `MyDmc.Web/src/components/Sidebar.tsx`
- `MyDmc.Web/src/components/AppLayout.tsx`
- `MyDmc.Web/src/app/settings/organization/page.tsx`
- `MyDmc.Web/src/context/TenantBootstrapContext.tsx`

Tasks:
1. **Sidebar Header Cleanup (`Sidebar.tsx:99–122`):**
   - Remove the hardcoded **`MyDMC.ai`** span (`L112–114`) and the tenant name subtitle (`L115–119`).
   - Remove the duplicate left-side tenant logo block so the logo lives solely in the top-right header (keeping the slim sidebar top bar focused on the Theme Toggle & Collapse button).
2. **Top-Right Logo-Only Header (`AppLayout.tsx:95–105`):**
   - Add a sleek, minimal top-right brand bar inside `<main>` (height `h-12` / `48px`, subtle bottom border or transparent sticky bar with `print:hidden` or print-friendly alignment):
     - Right-aligned (`justify-end`): renders **ONLY** `<img src={tenant.branding.logoUrl || '/mydmc-logo.svg'} alt={tenant.displayName} title={tenant.displayName} className="h-8 max-w-[160px] w-auto object-contain" data-testid="topbar-tenant-logo" />`.
     - Zero `"MyDMC.ai"` text, zero tenant name text, zero badge clutter beside the logo.
   - Ensure mobile viewports (`390×844`) keep the hamburger toggle left and the logo-only mark cleanly pinned right.
3. **Organization Preview & Tab Title Cleanup:**
   - `settings/organization/page.tsx:168–182`: Replace the preview's `"MyDMC.ai"` + text header with a miniature **top-right logo-only preview** + `"Unique Login Page Preview"` (`/{slug}/login`).
   - `TenantBootstrapContext.tsx:103–105`: Change `document.title` to `b.appTitle || config.displayName` (remove forced `— MyDMC.ai` suffix).
   - `settings/organization/page.tsx:144`: Ensure footer placeholder doesn't force `Powered by MyDMC.ai` when left blank unless explicitly typed by the tenant.

### 6.2 Atomic Sub-Tasks (`<= 120m` Guardrail)
- [ ] **90m** — `FrontendDesigner`: Refactor `Sidebar.tsx` (remove `"MyDMC.ai"` & text header) and add the top-right logo-only header slot in `AppLayout.tsx` (desktop + mobile responsive).
- [ ] **60m** — `FrontendLeadDeveloper`: Update `TenantBootstrapContext.tsx` (`document.title`) and `settings/organization/page.tsx` live preview card.

---

## 7. Workstream E — Pre-Seeded Interactive Demo Tenant (`demo-dmc`: 4 Projects, 22 Tours) (`@NebukadnezzarTeam` + `@Enterprise-DAI`)

**Estimate:** `7 SP` (`BE: 4 SP` · `AI: 3 SP`)

### 7.1 Tenant Profile & Sandbox Credentials
- **Slug:** `demo-dmc`
- **Display Name:** `Demo DMC` · **Legal Name:** `Demo DMC International Ltd.`
- **Plan Tier:** `Enterprise` (all modules & all 7 AI skills enabled for playground exploration)
- **Theme:** Emerald/Indigo (`primaryColor: #059669`, `accentColor: #6366f1`, `sidebarBg: #0f172a`)
- **Logo:** Crisp bundled SVG saved to `App_Data/Tenants/demo-dmc/branding/logo.svg`
- **Smart Agent Name:** **`Demo Smart Agent`**
- **Unique Login URL:** **`http://localhost:8001/demo-dmc/login`**
- **Seeded Sandbox Users** *(Dev/Staging password: `Demo@MyDmc2027!`; gated off when `ASPNETCORE_ENVIRONMENT=Production` unless explicitly enabled)*:

| Email | Name | Role | Purpose |
| :--- | :--- | :--- | :--- |
| `admin@demo-dmc.test` | Alex Mercer | `Administrator` | Full org branding, workflow, AI overlay & tour testing |
| `ops@demo-dmc.test` | Hannah Klein | `OperationsManager` | Cross-role Task Oversight & tour status transitions |
| `backoffice@demo-dmc.test` | Martin Horak | `BackOffice` | Hotel confirmations, rooming lists & role queue claiming |
| `guide1@demo-dmc.test` | Elena Novak | `Guide` | Mobile tour view & `/my-dashboard` Guide tasks |
| `guide2@demo-dmc.test` | Lukas Weber | `Guide` | Isolated Guide #2 visibility verification |

### 7.2 Master Data & Workflow Seed (Scoped Strictly to `demo-dmc`)
- **Statuses & Categories:** 6 `ProjectStatuses`, 6 `TourStatuses`, 11 `ServiceCategories` (all isolated by `TenantId`).
- **Hotels (6):** Prague, Vienna, Budapest, Salzburg, Munich, Zurich (with `SGL`/`DBL`/`TWN`/`TPL` rates).
- **Guides (4), Transport Companies/Drivers (3), Vendors (5)** (restaurants, cruise, museum passes).
- **Sprint M9 Task Templates:** Seed 2–3 phase task templates per Tour Status (`Proposal`, `Confirmed`, `In Progress`, `Completed`) mapped to `BackOffice`, `OperationsManager`, and `Guide`, plus realistic generated `Tour_TaskInstances` (mix of `Completed`, `InProgress`, `Open`, `Overdue`) so `/my-dashboard` lights up immediately.

### 7.3 Exact 4 Projects × 5–6 Tours Matrix (**22 Tours Total**)

| Project Code | Project Name | Tour Count | Tours (`Code` · Name · Status · Pax · Route) |
| :--- | :--- | :---: | :--- |
| **`DEMO-PRJ-01`** | **Imperial Central Europe Grand Series 2027** | **6 Tours** | `DEMO-CE-101` Prague–Vienna–Budapest Classic (`Completed`, 38 pax) · `DEMO-CE-102` Bohemia & Dresden Highlights (`In Progress`, 32 pax) · `DEMO-CE-103` Habsburg Capitals Spring (`Confirmed`, 44 pax) · `DEMO-CE-104` Royal Castle & Spa Loop (`Confirmed`, 28 pax) · `DEMO-CE-105` Golden Autumn Express (`Proposal`, 36 pax) · `DEMO-CE-106` Christmas Markets Edition (`Draft`, 40 pax) |
| **`DEMO-PRJ-02`** | **Alpine Lakes & Scenic Rail Collection** | **5 Tours** | `DEMO-AL-201` Salzburg & Hallstatt Discovery (`Completed`, 26 pax) · `DEMO-AL-202` Munich to Zurich Glacier Rail (`Confirmed`, 30 pax) · `DEMO-AL-203` Tyrolean Peaks & Lakes (`Confirmed`, 22 pax) · `DEMO-AL-204` Bavarian Castles & Alps (`Proposal`, 34 pax) · `DEMO-AL-205` Winter Alpine Panorama (`Draft`, 24 pax) |
| **`DEMO-PRJ-03`** | **Danube Heritage & Culinary Escapes** | **6 Tours** | `DEMO-DN-301` Wachau Wine & Abbeys (`In Progress`, 20 pax) · `DEMO-DN-302` Budapest Thermal & Gastronomy (`Confirmed`, 28 pax) · `DEMO-DN-303` Bratislava to Vienna River Loop (`Proposal`, 30 pax) · `DEMO-DN-304` Moravian Vineyards & Music (`Proposal`, 18 pax) · `DEMO-DN-305` Danube Delta Explorer (`Draft`, 24 pax) · `DEMO-DN-306` Early Spring Cruise Add-On (`Cancelled`, 16 pax) |
| **`DEMO-PRJ-04`** | **Corporate MICE & Executive Incentives Q2–Q3** | **5 Tours** | `DEMO-MC-401` FinTech Summit Prague (`Confirmed`, 65 pax) · `DEMO-MC-402` Nordic Pharma Retreat Vienna (`Confirmed`, 48 pax) · `DEMO-MC-403` Automotive Dealer Incentive (`Proposal`, 80 pax) · `DEMO-MC-404` AI Leadership Offsite Salzburg (`Draft`, 35 pax) · `DEMO-MC-405` Annual Partner Gala Budapest (`Draft`, 110 pax) |

Each tour includes: realistic arrival/departure dates spanning Q1–Q4 2027, `TourServices` (hotel + coach + guide + excursion), sample `Passengers`, `TourDailyPlans`, `TourFinancialLedger` / `CashflowMilestones`, and role-assigned `Tour_TaskInstances`.

### 7.4 `@Enterprise-DAI` Demo Private AI Knowledge Base
- Seed **8 `TenantPrivate` SOP/Policy documents** strictly under `demo-dmc` (`TenantId = demoTenant.Id`, `VisibilityScope = 'TenantPrivate'`), covering Demo DMC's margin floors (`22%` leisure / `28%` MICE), cancellation policy, guide per-diem, and preferred hotel tiers.
- Ensure `Demo Smart Agent` answers using **only** `PlatformShared` + `demo-dmc` data (zero UNO references).

### 7.5 Idempotent Execution & Reset Endpoint
- Startup hook in `Program.cs`: runs `DemoTenantSeeder.SeedAsync(...)` when `FeatureFlags:SeedDemoTenantOnStartup` is `true` (default `true` in `Development`, `false` in `Production`).
- SuperAdmin endpoint: `POST /api/platform/tenants/seed-demo` (idempotently creates or tops up `demo-dmc` without duplicating projects/tours).

### 7.6 Atomic Sub-Tasks (`<= 120m` Guardrail)
- [ ] **110m** — `FSDeveloper`: Implement `DemoTenantSeeder.cs` (tenant, logo SVG, 5 users, master data, 4 projects, 22 tours, services/passengers/daily plans/cashflow/tasks) + `POST /api/platform/tenants/seed-demo`.
- [ ] **85m** — `RAG_Implementation_agent` (`@Enterprise-DAI`): Seed 8 `TenantPrivate` Demo DMC KB documents + `fp16` vectors and verify `Demo Smart Agent` zero-bleed prompt isolation.

---

## 8. Workstream F — QA & E2E Test Automation (`@NebukadnezzarTeam`)

**Estimate:** `5 SP`  
**Target E2E File:** `tests/e2e/multi-tenant-login-branding-agent-demo.spec.ts` (stored in repo per `.agents/AGENTS.md` Rule #5)

### Master Test Cases Matrix (`TC-MT-01` – `TC-MT-12`)

| ID | Layer | Scenario | Expected Result |
| :--- | :---: | :--- | :--- |
| **`TC-MT-01`** | E2E | Log in at `/platform/login` as `SuperAdmin`; verify **`+ Add New Organization`** appears on both `/platform/tenants` and `/settings/organization`. | Accessible to `SuperAdmin`; hidden from non-`SuperAdmin` roles (`HTTP 403` on `/api/platform/*`). |
| **`TC-MT-02`** | E2E + API | Provision new org **`ABC`** (`slug: abc`) with custom logo & demo seed unchecked. | Returns `loginUrl: "/abc/login"`, auto-sets `smartAgentName: "ABC Smart Agent"`, persists logo in `App_Data/Tenants/abc/branding/`. |
| **`TC-MT-03`** | E2E | Open `http://localhost:8001/abc/login`. | Renders **only ABC's logo & branding**, zero tenant dropdown, zero `MyDMC.ai` text, and authenticates only ABC users. |
| **`TC-MT-04`** | E2E + API | Open `http://localhost:8001/does-not-exist-dmc/login`. | `GET /api/tenant/bootstrap/by-slug/does-not-exist-dmc` returns `HTTP 404`; UI shows `"Organization not found"` (no UNO fallback). |
| **`TC-MT-05`** | E2E | Verify `ABC` Smart Agent button, drawer header, and avatar after login as `ABC`. | Displays **`ABC Smart Agent`** and ABC's logo — zero `"Uno"` strings anywhere in DOM or greeting. |
| **`TC-MT-06`** | E2E | SuperAdmin uploads & removes logo for `ABC` from `/platform/tenants`. | Logo updates immediately on `/abc/login` and top-right app header; removal falls back cleanly to default emblem. |
| **`TC-MT-07`** | E2E | TenantAdmin uploads & clicks **Remove Logo** on `/settings/organization`. | `DELETE /api/tenant/organization/logo` clears custom file in `App_Data/Tenants/abc/branding/`, bumps config version, updates header live. |
| **`TC-MT-08`** | E2E | Inspect app chrome across `/dashboard`, `/tours`, `/settings/organization` on Desktop & Mobile (`390×844`). | **Zero `"MyDMC.ai"` text** in Sidebar/Header; **only logo image** rendered at top-right (`data-testid="topbar-tenant-logo"`). |
| **`TC-MT-09`** | E2E + API | Open `http://localhost:8001/demo-dmc/login` and log in as `admin@demo-dmc.test`. | Displays Demo DMC logo, **`Demo Smart Agent`**, **4 Projects**, and **22 Tours** (`6`, `5`, `6`, `5` per project). |
| **`TC-MT-10`** | E2E | Log in to `demo-dmc` as `guide1@demo-dmc.test` (`Guide`). | `/my-dashboard` displays only `guide1`'s assigned tours & tasks; logout redirects back to `/demo-dmc/login`. |
| **`TC-MT-11`** | xUnit | `@Enterprise-DAI` zero-bleed test: query `Demo Smart Agent` and `ABC Smart Agent` about internal policies & tours. | `0.0%` leakage of UNO DMC tours, SOPs, or `"Uno Smart Agent"` wording; `tenantId` isolation verified across SQL & vectors. |
| **`TC-MT-12`** | E2E | Regression check on `Uno DMC` (`Tenant #001` at `/uno-dmc/login` & root host). | Existing UNO users, data, workflows, and **`Uno Smart Agent`** continue working seamlessly with zero regressions. |

### Atomic Sub-Tasks (`<= 120m` Guardrail)
- [ ] **95m** — `Test_Automation_Engineer`: Add xUnit tests covering `by-slug` bootstrap 404/isolation, logo upload/delete + SVG guard, `DeriveDefaultSmartAgentName`, `DemoTenantSeeder` idempotency (`4` projects, `22` tours), and AI zero-bleed assertions.
- [ ] **115m** — `E2ETestManager`: Implement `tests/e2e/multi-tenant-login-branding-agent-demo.spec.ts` covering `TC-MT-01`–`TC-MT-12`.

---

## 9. Recommended Execution Order & Team Ownership Summary

```mermaid
flowchart LR
    W1["Phase 1 (Parallel)\n• WS-A BE: Org/Logo APIs (5 SP)\n• WS-B BE: /{slug}/login & by-slug API (4 SP)\n• WS-C AI: SmartAgent Prompt Hydrator (4 SP)"]
    W2["Phase 2 (Parallel)\n• WS-A FE: + Add Org & Logo UI (5 SP)\n• WS-B FE: Unique /{slug}/login Page (5 SP)\n• WS-C FE: Dynamic Smart Agent Drawer (3 SP)\n• WS-D FE: Logo-Only Top-Right Header (4 SP)"]
    W3["Phase 3\n• WS-E BE+AI: DemoTenantSeeder\n(4 Projects, 22 Tours, 8 KB Docs) (7 SP)"]
    W4["Phase 4\n• WS-F QA: xUnit + Playwright E2E\n(TC-MT-01..12) (5 SP)"]

    W1 --> W2 --> W3 --> W4
```

| Workstream | Story Points | Team(s) | Key Deliverables |
| :--- | :---: | :--- | :--- |
| **WS-A:** `+ Add New Organization` & Logo Mgmt | **10 SP** | `@NebukadnezzarTeam` | Wizard upgrades, SuperAdmin + TenantAdmin logo upload/remove, `/settings/organization` CTA |
| **WS-B:** Unique `/{tenantSlug}/login` Pages | **9 SP** | `@NebukadnezzarTeam` | `Program.cs` rewrites, `by-slug` public bootstrap, locked login UI, `/platform/login`, logout redirect |
| **WS-C:** Dynamic `{Tenant} Smart Agent` | **7 SP** | `@NebukadnezzarTeam` + `@Enterprise-DAI` | `smartAgentName` rule, `TenantSchemaPromptHydrator` YAML, `AIChatDrawer.tsx`, zero-bleed prompts |
| **WS-D:** Logo-Only Top-Right Header | **4 SP** | `@NebukadnezzarTeam` | Remove `MyDMC.ai` & header text from `Sidebar.tsx`, add top-right logo slot in `AppLayout.tsx`, update preview & title |
| **WS-E:** Demo Tenant (`4` Projects, `22` Tours) | **7 SP** | `@NebukadnezzarTeam` + `@Enterprise-DAI` | `DemoTenantSeeder.cs`, 5 role logins, 22 seeded tours, M9 tasks, 8 private KB docs |
| **WS-F:** xUnit + Playwright E2E Verification | **5 SP** | `@NebukadnezzarTeam` + `@Enterprise-DAI` | `TC-MT-01`–`TC-MT-12` in `tests/e2e/multi-tenant-login-branding-agent-demo.spec.ts` |
| **TOTAL** | **42 SP** | **Federated Delivery** | **Complete White-Label Multi-Tenant Experience** |
