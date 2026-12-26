# Bi-Directional ChatGPT ⇄ UNO ERP AI Robot REST API & OpenAPI 3.1 Knowledge, Rule Audit & Human-Approved Governance Bridge

**Prepared by:** `@Enterprise-DAI` (`@01-AI_team`), `@NebukadnezzarTeam`, and `@QuantumAI`  
**Target Iteration:** **`Sprint 17 (Next Sprint — Ready)`** (`GErsenCelebi/UNO_ERP` Epic `#171` + Stories `#172`–`#175` · `29 SP`, mirrored into `GErsenCelebi/MyDMCAI` `#50`)  
**Feature Flag:** `AiBridge_ChatGptOpenApiFederation` (Default: `true` for scoped read/evaluate & staged proposals; `0` direct unapproved DB mutations)

> [!IMPORTANT]
> **100% Stateless HTTPS REST + OpenAPI 3.1 (Zero MCP Dependency, Zero Capability Loss):** Built natively inside `Uno_API` for **MonsterASP shared IIS** and **ChatGPT Custom GPT Actions** (Web, Desktop & Mobile), enforcing `< 90 KB` paginated responses, scoped AES-256-GCM / SHA-256 Bearer API keys, PII/Payroll scrubbing, and **mandatory Human-in-the-Loop approval with immutable KB versioning**.

---

## 1. End-to-End Bi-Directional REST Architecture

![UNO DMC Bi-Directional ChatGPT <=> UNO ERP REST API Knowledge Bridge](diagrams/04_ChatGPT_UNO_BiDirectional_REST_Knowledge_Bridge.png)

---

## 2. REST API & OpenAPI 3.1 Endpoint Contract (`/api/ai-bridge/*`)

ChatGPT connects directly by importing `https://<host>/api/ai-bridge/openapi.json` into a **ChatGPT Custom GPT Action** using a scoped Bearer API Key generated in UNO ERP:

| Endpoint | Scope Required | Direction & Purpose |
| :--- | :---: | :--- |
| **`GET /api/ai-bridge/openapi.json`** | Public Schema | Auto-generated OpenAPI 3.1 specification tailored for ChatGPT Custom GPT Actions (`< 90 KB` pagination hints & tool descriptions). |
| **`GET /api/ai-bridge/capabilities`** | `bridge:capabilities:read` | Lists active ERP AI skills, Feature Flags, executable business constants (`10%` Guide Commission, `50%` Child Policy, `78/16/6` Room Split, `EC 561/2006` limits, `TourStatusCheckpoints` Gates 1–4), and schema versions. |
| **`POST /api/ai-bridge/kb/search`**<br>**`GET /api/ai-bridge/kb/digest`** | `bridge:kb:read` | Paginated (`pageSize <= 25`, `< 85 KB`) hybrid search & domain digest across `676+` `AiKnowledgeItems`, `41` `RoutePlanTemplates`, and `615` learned `ExcelFieldTags`. |
| **`POST /api/ai-bridge/compare-rules`** | `bridge:kb:read` | Compares a batch of ChatGPT policy assertions against ERP KB chunks + live C#/JSON rule parameters, returning `ALIGNED`, `MISSING_IN_ERP`, `OUTDATED_IN_ERP`, `CONFLICTING`, or `ERP_HAS_NEWER_REALITY`. |
| **`POST /api/ai-bridge/insights/realized-benchmarks`** | `bridge:insights:read` | **ERP Robot ➔ Teaches ChatGPT:** Returns aggregated, **100% PII-free & Payroll-masked** historical benchmarks (quoted vs. realized hotel/coach costs by city & season, actual tour margins, AR payment lag days, common status-gate blockers). |
| **`POST /api/ai-bridge/agent/evaluate`** | `bridge:evaluate:run` | **Mutual Query & Dry-Run Test Harness:** Executes benchmark prompts against `CashFlowCopilot`, `DeterministicPackageBuilder`, or `SoftBookingItineraryService` in read-only `dryRun` mode, returning answer + SQL provenance + rule trace + scorecard row in `[dbo].[AiBridgeEvaluationRuns]`. |
| **`POST /api/ai-bridge/proposals`**<br>**`GET /api/ai-bridge/proposals/feedback`** | `bridge:proposals:write` | Submits staged `KB_NEW_SOP`, `KB_UPDATE_SOP`, `RULE_PARAMETER_PATCH`, or `OPERATIONAL_ACTION_DRAFT` items into `[dbo].[AiBridgeProposals]` for human approval, and lets ChatGPT read back supervisor approval/rejection notes. |

---

## 3. Security, Versioning & Human-in-the-Loop Governance Tables

1. **`[dbo].[AiBridgeApiKeys]`:** Stores SHA-256 hashed Bearer tokens, `KeyPrefix` (`uno_brg_...`), `AllowedScopesCsv`, `AllowedRoleCeiling` (never exposes `Payroll Detail` unless explicitly granted and still aggregated-only), `RateLimitPerMinute`, `ExpiresAtUtc`, and `LastUsedAtUtc`.
2. **`[dbo].[AiKnowledgeItemVersions]`:** Every `AiKnowledgeItems` mutation snapshots `VersionNumber` (`v1`, `v2`, `v3`...), `PreviousQuestionPattern`, `PreviousAnswerMarkdown`, `PreviousKeywords`, `ChangeSource` (`'ChatGptBridgeApproved' | 'ManualAdmin' | 'MarkdownSync'`), `ApprovedByUserId`, and `ApprovedAtUtc` — enabling **1-click rollback** at any time.
3. **`[dbo].[AiBridgeProposals]`:** Staging inbox holding `ProposalType`, `DomainCategory`, `TargetEntityKey`, `CurrentErpSnapshotJson`, `ProposedContentJson`, `ConflictClassification`, `ChatGptRationale`, `Status` (`Pending | Approved | EditedAndApproved | Rejected | RolledBack`), and `ReviewerFeedbackNote`.
4. **`[dbo].[AiBridgeEvaluationRuns]`:** Persists benchmark scenario runs across the **3 existing reference domains** (*Financial Management / Cash-Flow*, *Tour Budgeting*, *Multi-City Quotation*) with alignment scores and latency metrics.

---

## 4. Sprint 17 (`Next Sprint — Ready`) Epic & Story Breakdown (`29 SP`)

| Issue | Layer & SP | Title | Assigned Teams & Lead Agents |
| :---: | :---: | :--- | :--- |
| **`#171`** | **`[EPIC]`**<br>`29 SP` *(Rollup)* | **`@Enterprise-DAI` Bi-Directional ChatGPT ⇄ UNO ERP REST API & OpenAPI 3.1 Knowledge, Rule Comparison & Human-Approved Governance Bridge** | `@Enterprise-DAI`, `@NebukadnezzarTeam` & `@QuantumAI`<br>`Orchestrator`, `@AIEngineer`, `TechLead`, `ProductOwner` |
| **`#172`** | **`[Backend]`**<br>`8 SP` | **Scoped Bearer Auth (`AiBridgeApiKeys`), OpenAPI 3.1 Action Schema, Capability/KB Introspection, Rule-Conflict Comparator & PII-Free Realized Insights API** | `@Enterprise-DAI` & `@NebukadnezzarTeam`<br>`@AIEngineer`, `RAG_Implementation_agent`, `FSDeveloper` |
| **`#173`** | **`[Backend]`**<br>`8 SP` | **Dry-Run Mutual Evaluation Harness (`/agent/evaluate`), Staged Proposal Queue (`AiBridgeProposals`), Immutable `AiKnowledgeItemVersions` & Human-Approved Action Executor** | `@Enterprise-DAI` & `@NebukadnezzarTeam`<br>`@AIEngineer`, `TechLead`, `FSDeveloper` |
| **`#174`** | **`[Frontend]`**<br>`8 SP` | **AI Governance & ChatGPT Bridge Studio: Side-by-Side Rule/KB Diff Approval Inbox, `v1..vN` Rollback Viewer, Benchmark Scorecards & OpenAPI Key Vault** | `@NebukadnezzarTeam` & `@Enterprise-DAI`<br>`FrontendLeadDeveloper`, `FrontendDesigner`, `Data_story_Telling_Agent` |
| **`#175`** | **`[QA]`**<br>`5 SP` | **`@QuantumAI` Bi-Directional Evaluation Suite (*Finance, Tour Budgeting & Quotation*), `<90KB` Action Payload Guard, Payroll/PII Zero-Leakage SecOps & Playwright E2E** | `@QuantumAI`, `@Enterprise-DAI` & `@NebukadnezzarTeam`<br>`Chief AI Benchmarking Architect`, `Test_Automation_Engineer`, `QAManager` |
