# Uno-DMC Official Website — Design Concept Brief (4-Option Edition)

**Prepared by:** `@NebukadnezzarTeam` (`DeliveryOrchestrator`, `ProductOwner`, `FrontendDesigner`, `FrontendLeadDeveloper`) & `@AgentRepo_Social` (`visual-design`, `seo-content-writer-agent`)  
**Updated:** December 20, 2026  
**Location:** `C:\Ersen\Projects_2025\Uno_ERP\docs\Website\`  
**Linked ERP App:** [https://uno-dmc.cz](https://uno-dmc.cz)

---

## 1. Deliverables Included

| Option | Interactive HTML | Hero JPEG | Full-Page JPEG | Theme Focus |
| :--- | :--- | :--- | :--- | :--- |
| **Option 03 — Dark Emerald & Brass Atelier** *(New)* | `option-3-dark-emerald-atelier.html` | `option-3-dark-emerald-atelier-hero.jpg` | `option-3-dark-emerald-atelier-full.jpg` | Deep detail: Day-by-Day Circuit Explorer, 6 Ground Craft Pillars, Seasons & Live Brief Configurator |
| **Option 04 — Midnight Velvet & Champagne** *(New)* | `option-4-midnight-editorial.html` | `option-4-midnight-editorial-hero.jpg` | `option-4-midnight-editorial-full.jpg` | Logo-matched midnight navy: Master-Detail Studio, VIP vs B2B Matrix & ERP Pipeline Preview |
| **Option 02 — Dark Obsidian** | `option-2-dark-obsidian.html` | `option-2-dark-obsidian-hero.jpg` | `option-2-dark-obsidian-full.jpg` | Pure obsidian editorial bento grid & *The Black Book* excursion ledger |
| **Option 01 — Light Editorial** | `option-1-light-editorial.html` | `option-1-light-editorial-hero.jpg` | `option-1-light-editorial-full.jpg` | Warm alabaster reference inspired by Quintessentially Travel / Jacada |
| **Comparison Hub** | `index.html` | — | — | Side-by-side 4-concept launcher & asset overview |

---

## 2. New High-Detail Dark Concepts

### Option 03 — Dark Emerald & Brass Atelier
- **Palette:** Emerald-Obsidian (`#070D0B`), Pine-Charcoal (`#0E1714`), Smoked Card (`#13201C`), Antique Brass (`#C8A25A`), Parchment Ivory (`#F4EFE6`), Sage-Slate (`#96A59E`).
- **Typography:** `Cinzel` + `Cormorant Garamond` + `Plus Jakarta Sans`.
- **Signature Detail Features:**
  - Interactive **Day-by-Day Circuit Explorer** switching across 4 complete ERP routes (*Golden Triangle 7D/6N*, *Bohemia Royal & Spa 4D/3N*, *Florence & Tuscany 5D/4N*, *Venice, Milan & Como 5D/4N*) with route-flow diagrams, day cards, ERP excursion codes, and dining notes.
  - **Six Pillars of Ground Craft** covering VIP arrivals, chauffeured fleet, licensed guides, hotel rooming, private cruises/recitals, and 24/7 duty desk.
  - **Seasonal Editions** strip (*Spring Blossom*, *Summer Lakes*, *Autumn Spa & Cellars*, *Winter Noel & NYE*).
  - **Bespoke Brief Configurator** with live updating Commission Dossier sidebar.

### Option 04 — Midnight Velvet & Champagne Editorial
- **Palette (directly matched to `uno-logo.png`):** Royal Midnight (`#070B14`), Navy-Velvet (`#0E1525`), Card (`#131C30`), Champagne Gold (`#D4B475`), Alabaster Silk (`#F6F2EB`), Silver-Slate (`#98A4BA`).
- **Typography:** `Cormorant Garamond` + `Inter` + `JetBrains Mono` (for aviation gateways and ERP tour codes).
- **Signature Detail Features:**
  - Split twilight hero with **Live Prague Operations Desk Telemetry Card**.
  - Interactive **Master-Detail Destination Studio** covering all 6 ERP collections with route nodes, 4-cell spec grid, excursion code table, and one-click route inquiry pre-fill.
  - 4-column moody **After-Hours & Heritage** gallery using our new bespoke detail shots.
  - **Private VIP Concierge vs. B2B Tour Operators & MICE** comparison matrix.
  - Stylized **Uno-ERP Live Dispatch Snapshot** preview card linked to `https://uno-dmc.cz`.

---

## 3. Complete Visual Asset Inventory (`./assets/`)

| Asset | Aspect | Description |
| :--- | :---: | :--- |
| `uno-logo.png` | 1:1 | Official Uno-DMC emblem (420×420 RGBA, navy + gold ring + white script) |
| `hero-prague-light.jpg` | 16:9 | Golden-hour sunlit Prague Castle & Charles Bridge |
| `hero-prague-dark.jpg` | 16:9 | Blue-hour twilight illuminated Prague Castle |
| `dest-golden-triangle.jpg` | 4:3 | Budapest Parliament at dusk & wooden river cruiser |
| `dest-vienna-opera.jpg` | 4:3 | Viennese Baroque concert hall & string quartet |
| `dest-hallstatt-alps.jpg` | 4:3 | Morning mist over Hallstatt lake & Austrian Alps |
| `dest-florence-tuscany.jpg` | 4:3 | Golden-hour Florence Duomo & Tuscan cypress hills |
| `dest-venice-como.jpg` | 4:3 | Mahogany water limousine on Venetian lagoon |
| `dest-concierge-vip.jpg` | 16:9 | Black chauffeur sedan at Prague palace hotel courtyard |
| `detail-cesky-krumlov.jpg` | 4:3 | *(New)* Twilight aerial of Český Krumlov castle & river bend |
| `detail-karlovy-vary.jpg` | 4:3 | *(New)* Dusk glow over Karlovy Vary Mill Colonnade |
| `detail-rome-twilight.jpg` | 4:3 | *(New)* Blue-hour Tiber River, Ponte Sant'Angelo & St. Peter's |
| `detail-private-dining.jpg` | 4:3 | *(New)* Candlelit vaulted European wine cellar private dining table |

---

## 4. Recommended Path to Production
1. Pick the winning dark direction (**Option 02**, **Option 03**, **Option 04**, or combine e.g. **Option 04's logo-matched Midnight Navy palette** with **Option 03's Day-by-Day Circuit Explorer & Brief Configurator**).
2. Confirm hosting topology: public website on `https://uno-dmc.cz` + ERP app on `https://erp.uno-dmc.cz` (zero route collision).
3. Proceed to Sprint 1 Next.js build with **EN / TR / CZ** multilingual routing, live inquiry API integration into Uno-ERP, and SEO metadata.
