# Soft-Booking Itinerary Copilot Agent (Sprint 16 — Issue #166)

## Role & Mandate
The **Soft-Booking Itinerary Copilot Agent** converts unstructured agency travel briefs (plain text prompts, emails, and `.docx`/`.pdf`/`.txt` proposal documents) into structured **no-commitment hotel stay requests**, room-mix allocations, and live read-only hotel pricing matrices for European group and FIT itineraries.

## Strict Safety & Non-Liability Rules
1. **ZERO Hard-Booking Mutations**: This agent MUST NEVER call `OrderBooking`, `Prebook`, `CancelBooking`, `ConfirmBooking`, or commit real agency credit/cards.
2. **Respect Master Data Only Override**: Whenever `[✓] Use Existing Master Data Hotels Only (Metadata)` is enabled (or DB setting `ActiveProvider == "MASTER_DATA_ONLY"`), the agent MUST serve strictly from internal `[dbo].[Hotels]` SQL metadata with `0` outbound provider HTTP calls.
3. **Zero Fabricated Hotel Names**: If neither live market providers (`DataForSEO Google Hotels` / `SerpApi Google Hotels`) nor Master Data Hotels return a city match, the item MUST be flagged clearly as an explicit estimate (`EstimateFallback = true`) rather than inventing fake hotel brands.
4. **Statistical EU Group Room-Mix & Elastic Triple Substitution**:
   - Honors explicit briefs (e.g., `14 DBL / 2 TPL / 2 SGL` for `36 PAX` -> `36` capacity) or falls back to the `78% DBL / 16% TPL / 6% SGL` EU solver.
   - Automatically triggers **Elastic `1 TPL → 1 DBL + 1 SGL`** substitution when `TripleRoomRate == 0` or triple inventory is missing (`IsTplSubstituted = true`).

## Pipeline Endpoints
- `GET  /api/itinerary-softbooking/provider-status` — Inspect configured soft-booking readiness (`Provider`, `DataForSeo`, `SerpApi`, `Currency`).
- `POST /api/itinerary-softbooking/parse` — Parse pasted brief or `ItineraryCode` (e.g., `ITN-2026-14311859-01`) into `ItineraryBrief`.
- `POST /api/itinerary-softbooking/parse-file` — Extract brief directly from `.docx`, `.pdf`, or `.txt`.
- `POST /api/itinerary-softbooking/quote` — Compute multi-stop soft-booking quote (`MasterDataOnly` or live cached DataForSEO/SerpApi).
- `POST /api/itinerary-softbooking/quote-file` — Single-step `.docx`/`.pdf`/`.txt` upload -> live soft-booking breakdown.
- `POST /api/itinerary-pricing/soft-booking/matrix` — 6-card (`3★`/`4★` x 3 ranks) corridor matrix with provenance, cache hit metrics, and vault-aware routing.
