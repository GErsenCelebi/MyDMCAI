# Setup Guide — Soft-Booking Hotel Providers (DataForSEO, SerpApi & Master Data Vault)

## 1. Zero-Deploy Admin Vault Configuration (Recommended)
Administrators can configure, rotate, and test hotel pricing providers directly in **Uno CRM → Settings → External Integrations** (`IntegrationProviderSettings` table, encrypted at rest using ASP.NET Core Data Protection):

1. Log in as an **Administrator** (`Settings -> External Integrations` is hidden from Viewer / Accountant / Guide / Manager and protected with `HTTP 403`).
2. Choose **Default Pricing Mode**:
   - `DATAFORSEO_GOOGLE_HOTELS` — Live market rates & star-filtered Google Hotels searches (`24h` SQL `Uno_DistributedCache`).
   - `MASTER_DATA_ONLY` — Strict offline mode using only Uno ERP `[dbo].[Hotels]` metadata (`0` outbound HTTP calls).
   - `SERPAPI_GOOGLE_HOTELS` — Optional secondary Google Hotels provider.
3. For DataForSEO, enter **API Login** (`email`) and **API Password** (base64-encoded for HTTP Basic Auth automatically; never logged or returned in plaintext).
4. Click **Test Connection** (`POST /api/settings/integrations/itinerary-hotel-provider/test-connection`) — executes zero-cost `GET /v3/appendix/user_data` to verify balance (`AccountBalanceUsd`) and verification status (`40104` handled gracefully with non-blocking fallback).

## 2. Optional Environment / User-Secrets Overrides
For headless CLI or CI environments where DB vault records are unset:
- `HotelPricing__Provider`: `dataforseo` | `serpapi` | `none`
- `HotelPricing__DataForSeo__Login` / `HotelPricing__DataForSeo__Password`
- `HotelPricing__SerpApi__ApiKey`
- `HotelPricing__CacheHours`: `24` (default)

## 3. Caching & Cost Protection
- Every live DataForSEO query uses deterministic key `itn:hotels:dfs:{city}:{countryCode}:{checkIn:yyyy-MM-dd}:{nights}` stored in `[dbo].[Uno_DistributedCache]` (`24h` TTL).
- Per-wizard toggle **`Use Existing Master Data Hotels Only (Metadata)`** overrides any global live provider on a per-request basis (`0` outbound API credits consumed).
