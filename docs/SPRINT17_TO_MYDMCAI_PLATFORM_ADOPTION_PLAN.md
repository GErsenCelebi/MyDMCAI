# Sprint 17 (`UNO_ERP` Project #6) → `MyDMC.ai` Platform Parity Audit & Adoption Plan (**Sprint M11**)

**Prepared by:** `@NebukadnezzarTeam` & `@Enterprise-DAI` (`@01-AI_team`)  
**Upstream Source:** [UNO_ERP Project #6](https://github.com/users/GErsenCelebi/projects/6) · [Sprint 17 Milestone (`#9`)](https://github.com/GErsenCelebi/UNO_ERP/milestone/9) (`13` open issues: `#167`–`#179`, **61 SP**)  
**Target Platform:** `GErsenCelebi/MyDMCAI` · [Sprint M11 Milestone (`#11`)](https://github.com/GErsenCelebi/MyDMCAI/milestone/11) (`11` open issues: `#68`–`#78`, **61 SP**) · [MyDMC.ai Project #12 (`78` total items)](https://github.com/users/GErsenCelebi/projects/12/views/1)

---

## 1. Parity Audit Summary (Live `MyDMCAI` Codebase vs. `UNO_ERP` Sprint 17)

| Track | Upstream (`UNO_ERP` S17) | Live `MyDMCAI` Codebase Status | Existing Backlog Coverage | Action Taken |
| :--- | :--- | :--- | :--- | :--- |
| **Track A:** Unified Metadata `[dbo].[Hotels]` Supplier Sync (RH/DFS) | `#167`–`#170` (**21 SP**) | **0% implemented** — `MyDmc.Api/Models/Hotel.cs` has no supplier sync columns; no `IMetadataHotelCatalogSyncService`, no `/api/hotels/supplier-sync` or `/refresh-supplier-rate`, no UI badges/modal/picker | Brief footnote added to `#21` only (no FE/QA stories) | Created full multi-tenant delivery: [`#69`](https://github.com/GErsenCelebi/MyDMCAI/issues/69) (`BE`), [`#70`](https://github.com/GErsenCelebi/MyDMCAI/issues/70) (`FE`), [`#71`](https://github.com/GErsenCelebi/MyDMCAI/issues/71) (`QA`) |
| **Track B:** `@Enterprise-DAI` Bi-Directional ChatGPT ⇄ ERP REST & Governance Bridge | `#171`–`#175` (**29 SP**) | **~10% stubbed** — `MultiTenantAiWorkspaceController.cs:234–256` exposes only 3 placeholder endpoints (`openapi.json`, `capabilities`, `kb/search`). Missing `AiBridgeApiKeys`, compliant OpenAPI 3.1, `/compare-rules`, `/insights/realized-benchmarks`, `/agent/evaluate`, `AiBridgeProposals`, `AiKnowledgeItemVersions`, delta KB sync fix, Governance Studio UI, and xUnit/E2E benchmarks | **0%** dedicated stories | Created full tenant-isolated delivery: [`#72`](https://github.com/GErsenCelebi/MyDMCAI/issues/72) (`AI/BE`), [`#73`](https://github.com/GErsenCelebi/MyDMCAI/issues/73) (`AI/BE`), [`#74`](https://github.com/GErsenCelebi/MyDMCAI/issues/74) (`FE`), [`#75`](https://github.com/GErsenCelebi/MyDMCAI/issues/75) (`QA`) |
| **Track C:** `WebsiteLive` Feature-Flagged Public Landing Page Gate | `#176`–`#179` (**11 SP**) | **0% implemented** — `FeatureFlagService.cs` lacks `WebsiteLive`; no `/api/public/landing-config`, no `<PublicWebsiteHomepage />`, no `AppLayout` bypass | **0%** backlog coverage | Created per-tenant Platform delivery: [`#76`](https://github.com/GErsenCelebi/MyDMCAI/issues/76) (`BE`), [`#77`](https://github.com/GErsenCelebi/MyDMCAI/issues/77) (`FE`), [`#78`](https://github.com/GErsenCelebi/MyDMCAI/issues/78) (`QA`) |

---

## 2. Key Multi-Tenant Platform Adaptations Required (Single-Tenant → SaaS Platform)

To ensure zero regressions, zero cross-tenant bleed, and clean MonsterASP single-host deployment, each Sprint 17 track is elevated from single-tenant `UNO_ERP` to **multi-tenant Platform architecture**:

| Dimension | `UNO_ERP` (Single-Tenant S17) | `MyDMC.ai` (Multi-Tenant Platform M11) |
| :--- | :--- | :--- |
| **Hotels Catalog (`Track A`)** | Single global `[dbo].[Hotels]` table & single DFS/RH API key | 4-Ring `TenantId` isolation on `[dbo].[Hotels]`, tenant-partitioned filtered indexes `(TenantId, RateHawkHid)` / `(TenantId, DataForSeoHotelId)`, credentials resolved per `TenantId` via `ITenantHotelSourcingResolver`, gated by 2D capability **`Sourcing.MetadataHotelCatalogSync`** |
| **ChatGPT AI Bridge (`Track B`)** | Single-company `uno_brg_...` keys & hardcoded UNO formulas (10% guide comm, 50% child, etc.) | **`mydmc_brg_...`** keys cryptographically bound to one `TenantId` (`ITenantScopedEntity`); `/capabilities` and `/compare-rules` read each tenant's live JSON Workflows, Service Maps, and `[dbo].[Ai_TenantSkillOverlays]`; human approval promotes KB updates into `[dbo].[AiKnowledgeItemVersions]` OR Layer-2 AI Overlays; gated by **`AI.ChatGptBiDirectionalBridge`** |
| **`WebsiteLive` Gate (`Track C`)** | Single global `WebsiteLive` flag redirecting `/` to `/login` | Per-tenant 2D capability **`Website.PublicLandingLive`** (alias `WebsiteLive`, strictly **default `false`**); anonymous `GET /api/public/landing-config` resolves per host/subdomain/slug and redirects to the tenant's unique **`/{slug}/login`** (Sprint M10) when OFF, or renders white-label `<PublicWebsiteHomepage />` when ON |
| **Local Ports & E2E** | Runs on `8000` / `8001` | Dedicated ports **`8100` (UI) / `8101` (API + SPA)** — zero conflict with legacy `Uno_ERP` on `8000` |

---

## 3. Complete 1:1 Traceability Matrix (`UNO_ERP` S17 → `MyDMCAI` Sprint M11)

| `UNO_ERP` Issue(s) | `MyDMCAI` Issue | Type / Track | Title | Priority / Size / SP | Team(s) |
| :--- | :--- | :---: | :--- | :---: | :--- |
| `#167`, `#171`, `#176` | [`#68`](https://github.com/GErsenCelebi/MyDMCAI/issues/68) | **EPIC (`M11`)** | Sprint 17 Platform Parity & Multi-Tenant Adoption (Links `#69`–`#78`) | `P0` · `XL` · **61 SP** | `@NebukadnezzarTeam` + `@Enterprise-DAI` |
| `#167`, `#168` | [`#69`](https://github.com/GErsenCelebi/MyDMCAI/issues/69) | `[Backend]` (`A`) | `M11-BE-01`: Multi-Tenant Unified `[dbo].[Hotels]` Supplier Sync (RH/DFS), Contract-Rate Shield & Refresh API | `P0` · `M` · **8 SP** | `@NebukadnezzarTeam` + `@Enterprise-DAI` |
| `#167`, `#169` | [`#70`](https://github.com/GErsenCelebi/MyDMCAI/issues/70) | `[Frontend]` (`A`) | `M11-FE-01`: Master Data Hotels RH/DFS/Contracted Badges, Regional Prefetch Modal & Manual Itinerary Picker | `P0` · `M` · **8 SP** | `@NebukadnezzarTeam` |
| `#167`, `#170` | [`#71`](https://github.com/GErsenCelebi/MyDMCAI/issues/71) | `[QA]` (`A`) | `M11-QA-01`: Hotel Sync De-Dup, Contract-Rate Shield, Cross-Tenant Isolation xUnit & Playwright E2E | `P1` · `S` · **5 SP** | `@NebukadnezzarTeam` |
| `#171`, `#172` | [`#72`](https://github.com/GErsenCelebi/MyDMCAI/issues/72) | `[Backend]` (`B`) | `M11-AI-01`: Tenant-Bound `AiBridgeApiKeys`, OpenAPI 3.1 Spec, JSON-Workflow Rule Comparator & PII-Masked Insights | `P0` · `M` · **8 SP** | `@Enterprise-DAI` + `@NebukadnezzarTeam` |
| `#171`, `#173` | [`#73`](https://github.com/GErsenCelebi/MyDMCAI/issues/73) | `[Backend]` (`B`) | `M11-AI-02`: Dry-Run `/agent/evaluate`, `AiBridgeProposals` Approval Queue, KB `v1..vN` Rollback & Delta Sync | `P0` · `M` · **8 SP** | `@Enterprise-DAI` + `@NebukadnezzarTeam` |
| `#171`, `#174` | [`#74`](https://github.com/GErsenCelebi/MyDMCAI/issues/74) | `[Frontend]` (`B`) | `M11-FE-02`: Tenant AI Governance & ChatGPT Bridge Studio (Diff Inbox, Rollback, Scorecards & Key Vault) | `P0` · `M` · **8 SP** | `@NebukadnezzarTeam` + `@Enterprise-DAI` |
| `#171`, `#175` | [`#75`](https://github.com/GErsenCelebi/MyDMCAI/issues/75) | `[QA]` (`B`) | `M11-QA-02`: ChatGPT Bridge SecOps (Key Isolation, Zero-Direct-Write, `<90KB`, PII Mask) & E2E | `P1` · `S` · **5 SP** | `@Enterprise-DAI` + `@NebukadnezzarTeam` |
| `#176`, `#177` | [`#76`](https://github.com/GErsenCelebi/MyDMCAI/issues/76) | `[Backend]` (`C`) | `M11-BE-02`: Per-Tenant `WebsiteLive` Capability Flag (Default OFF) & `GET /api/public/landing-config` | `P1` · `S` · **3 SP** | `@NebukadnezzarTeam` |
| `#176`, `#178` | [`#77`](https://github.com/GErsenCelebi/MyDMCAI/issues/77) | `[Frontend]` (`C`) | `M11-FE-03`: Per-Tenant Root `/` `WebsiteLive` Gate, `<PublicWebsiteHomepage />` & `/{slug}/login` CTA | `P1` · `S` · **5 SP** | `@NebukadnezzarTeam` |
| `#176`, `#179` | [`#78`](https://github.com/GErsenCelebi/MyDMCAI/issues/78) | `[QA]` (`C`) | `M11-QA-03`: `WebsiteLive` Default-OFF Guard, Differential Tenant Toggle xUnit & Playwright E2E | `P1` · `S` · **3 SP** | `@NebukadnezzarTeam` |
| **13 Upstream** | **11 Issues** | **3 Tracks** | **Total Sprint M11 Scope (Due `2027-06-04`)** | **61 SP** | **Federated Delivery** |
