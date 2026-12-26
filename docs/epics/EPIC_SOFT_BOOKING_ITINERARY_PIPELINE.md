# [FEATURE] AI Soft-Booking Itinerary Pipeline with Live Hotel Pricing & Route Intelligence

```yaml
---
name: Feature (Epic)
about: Generalized multi-city EU route & brief extraction from prompts or proposal documents with live read-only hotel pricing for soft-booking itineraries
title: "[FEATURE] AI Soft-Booking Itinerary Pipeline with Live Hotel Pricing & Route Intelligence"
labels: ["epic", "enhancement", "ai-copilot", "soft-booking", "sprint-16"]
milestone: "Sprint 16"
team: "@NebukadnezzarTeam & @Enterprise-DAI"
---
```

## 1. Executive Summary
Previously, the Uno ERP Itinerary Co-pilot and Soft-Booking flows silently fell back to hardcoded Budapest–Vienna–Prague routes whenever non-BVP cities (e.g., Milan, Turin, Genoa, Pisa, Florence, Venice, Rome, Naples) were requested, and `RateHawkHotelService.cs` / `RateHawkSoftBookingGateway.cs` returned hardcoded or fabricated hotel names and prices without calling live hotel APIs (`api.worldota.net`) or usable RateHawk API keys (`RATEHAWK_KEY_ID` / `RATEHAWK_API_KEY`).

This Epic delivers a generalized **Soft-Booking Itinerary Pipeline** capable of identifying routes, cities, dates, and room mixes from either high-level text prompts or uploaded proposal documents (e.g., the 5 Italian hub proposals in `docs/itienanarysamples/`), generating structured city hotel stay requests, and returning realistic day-by-day soft-booking itineraries priced via live read-only hotel pricing providers (SerpApi / DataForSEO) without requiring pre-seeded Master Data hotels.

## 2. Business Value & Outcome
- **Target Audience / Beneficiary**: DMC Sales & Proposal Teams, Product Managers, Itinerary Designers, and the `@Enterprise-DAI` AI Copilot.
- **Measurable Business Impact**:
  - Eliminates silent Budapest–Vienna–Prague fallbacks across arbitrary European itineraries (Italy, Germany, Switzerland, Benelux, Central Europe, etc.).
  - Produces live market soft-booking hotel quotes (real hotel names + room-mix pricing across SGL/DBL/TPL) directly from high-level briefs or `.docx`/`.pdf` client inquiries without manual Master Data setup.
  - Clearly distinguishes live provider quotes from fallback estimates with transparent source provenance.

## 3. Scope Boundaries

### In Scope
- Generalized European City Gazetteer (`EuCityGazetteer.cs`) supporting multi-lingual city names, regions, hubs, and airport/corridor resolution.
- Multi-format `ItineraryBriefExtractor.cs` parsing both free-text prompts and uploaded `.docx`/`.pdf`/`.txt` proposal documents into structured `ItineraryStayLeg` hotel stay requests (city, check-in/out dates, nights, room mix SGL/DBL/TPL, star rating, location preference).
- Live read-only hotel pricing provider abstractions (`HotelPriceProviders.cs`) supporting SerpApi / DataForSEO (and clean readiness for RateHawk API keys when provisioned in user secrets/environment).
- Soft-booking quote orchestrator (`SoftBookingItineraryService.cs`), LLM extraction prompts (`SoftBookingPrompts.cs`), and REST controller (`ItinerarySoftBookingController.cs`).
- Copilot agent wiring (`ItineraryCopilotAgentService.cs`), declarative LLM prompt & JSON schema artifacts (`Uno_API/Agents/SoftBookingItineraryAgent.md`), and DI / `HttpClient` registration (`Program.cs`).
- Frontend AI Copilot Drawer, document upload, and Soft-Booking Wizard integration displaying live hotel names, room-mix totals, and source provenance.
- Automated E2E validation suite (`tests/e2e/test_soft_booking_italian_samples.py`) against the 5 Italian sample documents in `docs/itienanarysamples/` plus setup guide and final report.

### Out of Scope
- Hard-booking transactions or committing reservations without explicit human confirmation and live RateHawk B2B API keys (`RATEHAWK_KEY_ID` / `RATEHAWK_API_KEY`).
- Storing third-party portal passwords or API secrets inside source control or markdown documentation.

## 4. Architecture & Current WIP State

> [!IMPORTANT]
> **Sprint 16 Architecture & Documentation Alignment (`2026-12-13`):**
> - **2-Mode Zero-Liability Soft-Booking Engine (`#161`–`#164`):** Operators can toggle **`[✓] Use Existing Master Data Hotels Only (Metadata)`** (`[dbo].[Hotels]`, `0` outbound HTTP calls) OR query **`DataForSEO` Live Google Hotels API** (`POST /v3/business_data/google/hotel_searches/live`, `24h` cached in `[dbo].[Uno_DistributedCache]`), with encrypted credentials managed in **Settings → External Integrations** (`ItineraryHotelProviderSettingsPanel.tsx` / `[dbo].[IntegrationProviderSettings]`).
> - **Operator & Technical Manuals:** See [USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md](../USER_MANUAL_ITINERARY_AND_AI_DAILY_PLAN_MANAGER.md), [USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md](../USER_MANUAL_RATEHAWK_SOFT_AND_HARD_BOOKING_GUIDE.md), and [SETUP_GUIDE_SOFT_BOOKING_HOTEL_PROVIDERS.md](../SETUP_GUIDE_SOFT_BOOKING_HOTEL_PROVIDERS.md).

### Current Scaffolded WIP Artifacts (Unverified)
- `Uno_API/Uno_API/Services/ItineraryCopilot/SoftBooking/SoftBookingDtos.cs`
- `Uno_API/Uno_API/Services/ItineraryCopilot/SoftBooking/EuCityGazetteer.cs`
- `Uno_API/Uno_API/Services/ItineraryCopilot/SoftBooking/ItineraryBriefExtractor.cs`
- `Uno_API/Uno_API/Services/ItineraryCopilot/SoftBooking/HotelPriceProviders.cs`
- `Uno_API/Uno_API/Services/ItineraryCopilot/SoftBooking/SoftBookingItineraryService.cs`
- `Uno_API/Uno_API/Services/ItineraryCopilot/SoftBooking/SoftBookingPrompts.cs`
- `Uno_API/Uno_API/Controllers/ItinerarySoftBookingController.cs`
- Partial DI/wiring edits in `Uno_API/Uno_API/Program.cs` and `Uno_API/Uno_API/Services/ItineraryCopilot/ItineraryCopilotAgentService.cs`

### Planned Remaining Artifacts
- `Uno_API/Agents/SoftBookingItineraryAgent.md` (LLM prompt & JSON output schemas)
- Frontend integration in `Uno_CRM/src/components/AIChatDrawer.tsx` & Soft-Booking Wizard components
- `tests/e2e/test_soft_booking_italian_samples.py`
- Setup guide & configuration instructions for live hotel pricing provider keys

## 5. User Story Breakdown (Sprint 16)

> Strictly separated into `[Backend]`, `[Frontend]`, and `[QA / E2E]` tickets per project governance rules.

### 🔄 Story 1: [Backend / AI] Generalized EU City Gazetteer, Multi-Format Brief Extractor & Hotel Stay Request Generator
- **Status**: **READY FOR SPRINT 16 (In Progress / Unverified)** | **Lead Team**: `@Enterprise-DAI` | **Story Points**: 5 | **Priority**: P0 (Critical)
- **As an** Itinerary Sales Specialist,
- **I want** the backend to extract routes, cities, stay durations, and room mixes from either natural-language prompts or uploaded `.docx`/`.pdf` proposals without falling back to BVP,
- **So that** any European multi-city or single-hub inquiry produces accurate structured hotel stay legs.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** a prompt listing non-BVP cities (e.g., `Milan - Turin - Genoa - Pisa - Florence - San Marino - Venice`), **When** `EuCityGazetteer` and `ItineraryBriefExtractor` process the request, **Then** every city is resolved accurately with zero silent fallback to Budapest–Vienna–Prague.
  - `[AC-02]` **Given** any proposal document from `docs/itienanarysamples/` (e.g., `Rome_Lazio`, `Florence_Tuscany`, `Milan_Lombardy`, `Venice_Veneto`, `Naples_Campania`), **When** brief extraction runs, **Then** it outputs exact hub city, check-in `2026-12-14`, `4` nights (plus optional `+1` night flag), `4★`, and room mix `14 DBL, 2 TPL, 2 SGL` (`18` rooms / `36` pax).

### 🔄 Story 2: [Backend / AI] Live Read-Only Hotel Pricing Providers & Soft-Booking Quote Orchestrator
- **Status**: **READY FOR SPRINT 16 (In Progress / Unverified)** | **Lead Team**: `@Enterprise-DAI` | **Story Points**: 8 | **Priority**: P0 (Critical)
- **As a** DMC Proposal Coordinator,
- **I want** `SoftBookingItineraryService` and `ItinerarySoftBookingController` to query live read-only hotel pricing providers (SerpApi / DataForSEO) per stay leg,
- **So that** soft-booking itineraries include real available hotel names, per-room-type market rates, and transparent provider provenance without Master Data pre-seeding.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** structured `ItineraryStayLeg` requests and configured provider keys (`SerpApi` / `DataForSEO`), **When** `SoftBookingItineraryService` executes, **Then** it retrieves real hotel candidates matching star rating/location and computes SGL/DBL/TPL totals per stay leg and overall itinerary.
  - `[AC-02]` **Given** missing or rate-limited provider credentials, **When** a quote is requested, **Then** the API clearly labels provenance (never masquerading fallback estimates as live RateHawk B2B responses).

### 🔄 Story 3: [Backend / AI] Copilot Agent Wiring, LLM Prompt/Schema Artifacts & Clean Build Verification
- **Status**: **READY FOR SPRINT 16 (In Progress)** | **Lead Team**: `@Enterprise-DAI` | **Story Points**: 5 | **Priority**: P1 (High)
- **As an** `@Enterprise-DAI` AI Engineer,
- **I want** `ItineraryCopilotAgentService` fully wired to `SoftBookingItineraryService`, documented via `Uno_API/Agents/SoftBookingItineraryAgent.md`, and passing `dotnet build`,
- **So that** Copilot chat and document upload routes execute the soft-booking pipeline cleanly with zero build locks or regressions.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** the `Uno_API` solution is built cleanly without locked host processes (`MSB3027` resolved), **When** `dotnet build` runs, **Then** compilation completes with 0 errors across all `SoftBooking` services and controllers.
  - `[AC-02]` **Given** a chat or upload request invoking `ItineraryCopilotAgentService`, **When** routes/cities or proposal briefs are detected, **Then** it invokes `SoftBookingItineraryService` using the schemas defined in `Uno_API/Agents/SoftBookingItineraryAgent.md`.

### ⏳ Story 4: [Frontend] AI Copilot Drawer, Document Upload & Soft-Booking Wizard UI Integration
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@NebukadnezzarTeam` | **Story Points**: 5 | **Priority**: P1 (High)
- **As a** DMC Sales User,
- **I want** the AI Copilot Drawer and Soft-Booking Wizard to display real soft-booking hotel options, room-mix breakdowns, and provider provenance badges,
- **So that** I can review, adjust, and save live-priced itineraries directly into a Project.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** a user submits a multi-city brief or uploads a proposal document in `AIChatDrawer.tsx` or opens `open-softbooking-wizard-btn`, **When** the quote response returns, **Then** the UI renders per-city hotel names, star ratings, SGL/DBL/TPL nightly/total rates, and source provenance badges (`SerpApi` / `DataForSEO` / `Estimate`).
  - `[AC-02]` **Given** the user approves a soft-booking itinerary, **When** saving to a Project, **Then** `ProjectItineraries` persists the structured stay legs and quoted prices accurately.

### ⏳ Story 5: [QA / E2E] Italian Samples Validation Suite (`tests/e2e/test_soft_booking_italian_samples.py`) & Setup Guide
- **Status**: **READY FOR SPRINT 16** | **Lead Team**: `@NebukadnezzarTeam` + `@Enterprise-DAI` | **Story Points**: 5 | **Priority**: P1 (High)
- **As a** QA / E2E Automation Engineer,
- **I want** automated validation across the 5 Italian proposal samples in `docs/itienanarysamples/` plus a clear setup guide for provider keys,
- **So that** extraction accuracy, soft-booking pricing calculation, and UI rendering are regression-tested end-to-end.
- **Acceptance Criteria**:
  - `[AC-01]` **Given** all 5 Italian destination documents (`Rome_Lazio`, `Florence_Tuscany`, `Milan_Lombardy`, `Venice_Veneto`, `Naples_Campania` and `_woCost` variants) in `docs/itienanarysamples/`, **When** `tests/e2e/test_soft_booking_italian_samples.py` executes, **Then** 100% of extracted stay legs match expected dates (`14–18 Dec 2026`), nights (`4`), room mix (`14 DBL / 2 TPL / 2 SGL`), and `4★` constraints.
  - `[AC-02]` A concise Setup & Operations Guide documents user-secret / environment variable configuration (`SerpApi`, `DataForSEO`, optional `RateHawk`) without exposing credentials.

## 6. Definition of Done
- Clean `dotnet build` and `Uno_CRM` frontend build with 0 errors.
- All 5 child stories (`[Backend]`, `[Frontend]`, `[QA / E2E]`) implemented and verified.
- Automated test suite `tests/e2e/test_soft_booking_italian_samples.py` passes cleanly in `tests/e2e/`.
- `@NebukadnezzarTeam` (`ProductOwner`, `QAManager`, `E2ETestManager`) and `@Enterprise-DAI` sign-off before closing this Epic.
