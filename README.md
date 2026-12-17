# MyDMC.ai — Enterprise Multi-Tenant AI-Native B2B DMC SaaS Platform

**MyDMC.ai** evolves the proven `.NET 10` + Next.js 16 + Portable `fp16` Vector RAG core of `UnoERP` into a **single-deployable, MonsterASP-ready Multi-Tenant DMC SaaS Platform** where:
- **`Uno DMC Czechia` (`Tenant #001`)** operates with **100% seamless Day-1 invisible cutover** (`uno-dmc.cz` / `site84253` primary host auto-resolution + `UnoClassicCompatibilityPreset.json`).
- **Any additional DMC (`Tenant #002..#N`)** onboards in **`< 60 seconds`** with its own **JSON E2E Workflow State Machine (Project & Tour Statuses + Transition Dependencies)**, **JSON Service Maps & Itinerary Rules**, **Dynamic Metadata & Dashboards**, **2D Capability & Feature-Flag Matrix**, and **Layer-3 Country Adapters** (`POHODA`, `Xero`, `DATEV`, `CSV`, `DataForSEO`, `SerpApi`, `RateHawk ETG v3`).
- **3-Layer Hotfix Anti-Coupling Architecture** ensures **~85% of tenant-specific fixes** apply in `< 30 seconds` via versioned `RFC 7396 JSON Merge Patch` overlays (`ZERO` C# recompile, `ZERO` MonsterASP redeploy), while platform fixes upgrade all DMCs cleanly.
- **`@Enterprise-DAI` Shared AI Skills over 6 Strictly Split Data Planes** make all **7 stateless AI skills** available to every tenant while maintaining **0.0% cross-tenant SQL/Vector/Cache bleed**.

## Quick Links
- **📚 Official 13-Page Platform Wiki:** [MyDMC.ai GitHub Wiki](https://github.com/GErsenCelebi/MyDMCAI/wiki)
- **📋 Sprints `M1–M8` Backlog (`49` Epics & Stories, `297 SP`):** [MyDMC.ai Issues](https://github.com/GErsenCelebi/MyDMCAI/issues) · [MyDMC.ai Project V2 Board (`#12`)](https://github.com/users/GErsenCelebi/projects/12)
- **📐 Master Architecture, Development, Deployment & Feature-Flag Blueprint:** [docs/MYDMCAI_PLATFORM_REARCHITECTURE_BLUEPRINT.md](docs/MYDMCAI_PLATFORM_REARCHITECTURE_BLUEPRINT.md)

---

## Visual Architecture & Capability Matrix

![MonsterASP Single-Host Modular Monolith & 4-Ring Isolation](docs/diagrams/01_MyDMCAI_MultiTenant_Platform_Architecture.png)

![3-Layer Hotfix Anti-Coupling, JSON Workflows & Shared AI Skills](docs/diagrams/03_MyDMCAI_JSON_Workflow_AntiCoupling_and_MonsterASP.png)

![2D Tenant Capability & Feature-Flag Matrix](docs/diagrams/02_MyDMCAI_2D_Tenant_Capability_and_AI_Matrix.png)
