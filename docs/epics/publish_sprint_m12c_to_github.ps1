param(
    [string]$Repo = "GErsenCelebi/MyDMCAI",
    [int]$MilestoneNumber = 12,
    [int]$ProjectNumber = 12,
    [string]$Owner = "GErsenCelebi",
    [switch]$MarkWipAsDone,
    [switch]$WhatIf
)

$ErrorActionPreference = "Stop"

# Verify gh CLI is available
$ghCmd = Get-Command gh -ErrorAction SilentlyContinue
if (-not $ghCmd) {
    throw "GitHub CLI ('gh') not found on PATH. Install gh (https://cli.github.com/) and run 'gh auth login', then re-run this script."
}

# Helper: resolve Project V2 Board ID, Status field ID, and option IDs
function Get-ProjectStatusMeta {
    param([string]$Login, [int]$Number)
    $query = @"
query {
  user(login: "$Login") {
    projectV2(number: $Number) {
      id
      field(name: "Status") {
        ... on ProjectV2SingleSelectField {
          id
          options { id name }
        }
      }
      items(first: 100) {
        nodes {
          id
          fieldValueByName(name: "Status") {
            ... on ProjectV2ItemFieldSingleSelectValue { name }
          }
          content {
            ... on Issue { number state title url }
          }
        }
      }
    }
  }
}
"@
    $resp = gh api graphql -f query="$query" | ConvertFrom-Json
    return $resp.data.user.projectV2
}

function Set-ProjectItemStatus {
    param(
        [string]$ProjectId,
        [string]$ItemId,
        [string]$StatusFieldId,
        [string]$OptionId,
        [string]$OptionLabel,
        [switch]$DryRun
    )
    if (-not $OptionId) {
        Write-Warning "Status option '$OptionLabel' not found on Project #$ProjectNumber; skipping status update."
        return
    }
    if ($DryRun) {
        Write-Host "[WHATIF] Would set item $ItemId -> '$OptionLabel'"
        return
    }
    $mut = @"
mutation {
  updateProjectV2ItemFieldValue(input: {
    projectId: "$ProjectId"
    itemId: "$ItemId"
    fieldId: "$StatusFieldId"
    value: { singleSelectOptionId: "$OptionId" }
  }) {
    projectV2Item { id }
  }
}
"@
    gh api graphql -f query="$mut" | Out-Null
    Write-Host "[STATUS] Set item $ItemId -> '$OptionLabel'"
}

function Resolve-StatusOptionId {
    param($Options, [string[]]$PreferredNames)
    foreach ($name in $PreferredNames) {
        $found = $Options | Where-Object { $_.name -ieq $name } | Select-Object -First 1
        if ($found) { return @{ Id = $found.id; Name = $found.name } }
    }
    return $null
}

# Resolve milestone title
$msJson = gh api "repos/$Repo/milestones/$MilestoneNumber" | ConvertFrom-Json
$milestoneTitle = [string]$msJson.title
Write-Host "Target Milestone #${MilestoneNumber}: $milestoneTitle"

# Fetch Project V2 Board metadata
$project = Get-ProjectStatusMeta -Login $Owner -Number $ProjectNumber
$projectId = $project.id
$statusFieldId = $project.field.id
$statusOptions = $project.field.options
$optDone = Resolve-StatusOptionId -Options $statusOptions -PreferredNames @("Done", "Completed", "Closed")
$optReview = Resolve-StatusOptionId -Options $statusOptions -PreferredNames @("In Review", "Review", "In Progress", "Ready")
$optReady = Resolve-StatusOptionId -Options $statusOptions -PreferredNames @("Ready", "Todo", "Backlog")

Write-Host "Project #$ProjectNumber ID=$projectId | Done=$($optDone.Name) | Review=$($optReview.Name) | Ready=$($optReady.Name)"

# ==============================================================================
# PHASE 1: Sync all existing CLOSED GitHub issues on Board #12 to Status = Done
# ==============================================================================
Write-Host "=== PHASE 1: Sync existing closed issues to Done on Project #$ProjectNumber ==="
$syncedDone = 0
foreach ($node in $project.items.nodes) {
    $issue = $node.content
    if (-not $issue -or -not $issue.number) { continue }
    $curStatus = [string]$node.fieldValueByName.name
    if ($issue.state -eq "CLOSED" -and $curStatus -ine "Done") {
        Write-Host "[SYNC] Closed issue #$($issue.number) currently '$curStatus' -> Done"
        Set-ProjectItemStatus -ProjectId $projectId -ItemId $node.id -StatusFieldId $statusFieldId -OptionId $optDone.Id -OptionLabel $optDone.Name -DryRun:$WhatIf
        $syncedDone++
    }
}
Write-Host "Phase 1 closed-issue sync candidates: $syncedDone"

# Fetch all repo issues & labels for idempotent create/update
$existing = (gh issue list -R $Repo --state all --limit 250 --json number,title,state,url) | ConvertFrom-Json
$repoLabels = ((gh label list -R $Repo --limit 100 --json name) | ConvertFrom-Json) | ForEach-Object { $_.name }

function Ensure-Issue {
    param(
        [hashtable]$Spec,
        [string]$TargetState,       # "closed" | "open"
        [hashtable]$TargetOption    # @{ Id=...; Name=... }
    )
    $match = $existing | Where-Object { $_.title -eq $Spec.Title } | Select-Object -First 1
    $url = $null
    $num = $null

    if ($match) {
        $url = $match.url
        $num = $match.number
        Write-Host "[EXISTS] #$num ($($match.state)) $url"
    } else {
        $validLabels = $Spec.Labels | Where-Object { $repoLabels -contains $_ }
        if ($WhatIf) {
            Write-Host "[WHATIF] Would create [$TargetState / $($TargetOption.Name)]: $($Spec.Title)"
            return
        }
        $createArgs = @("issue", "create", "-R", $Repo, "--title", $Spec.Title, "--body", $Spec.Body, "--milestone", $milestoneTitle)
        foreach ($lbl in $validLabels) { $createArgs += @("--label", $lbl) }
        $url = (gh @createArgs).Trim()
        if ($url -match "/issues/(\d+)$") { $num = [int]$matches[1] }
        Write-Host "[CREATED] #$num $url"
    }

    if ($TargetState -eq "closed" -and ($null -eq $match -or $match.state -ne "CLOSED")) {
        if ($WhatIf) {
            Write-Host "[WHATIF] Would close #$num"
        } else {
            gh issue close $num -R $Repo --reason "completed" | Out-Null
            Write-Host "[CLOSED] #$num"
        }
    }

    if ($ProjectNumber -gt 0 -and $url) {
        if ($WhatIf) {
            Write-Host "[WHATIF] Would ensure #$num on Project #$ProjectNumber -> '$($TargetOption.Name)'"
        } else {
            $addJson = gh project item-add $ProjectNumber --owner $Owner --url $url --format json | ConvertFrom-Json
            if ($addJson.id -and $TargetOption) {
                Set-ProjectItemStatus -ProjectId $projectId -ItemId $addJson.id -StatusFieldId $statusFieldId -OptionId $TargetOption.Id -OptionLabel $TargetOption.Name
            }
        }
    }
}

# ==============================================================================
# PHASE 2: Record Already-Implemented Baseline (Done) & Local WIP (#10-#11)
# ==============================================================================
Write-Host "=== PHASE 2: Record M12C-BASE-01 (Done) & M12C-WIP-01 ==="

Ensure-Issue -TargetState "closed" -TargetOption $optDone -Spec @{
    Title  = "[Done] M12C-BASE-01: Verified UNO_ERP Operational Fixes Baseline (#1-#9 — Already Implemented & Pushed on 4889de0)"
    Labels = @("enhancement", "team:NebukadnezzarTeam", "agent:TechLead", "agent:QAManager")
    Body   = @"
Verified parity baseline for **9 operational fixes** from ``UNO_ERP`` ``Fixes`` stream that are **already implemented, tested, and pushed** on ``GErsenCelebi/MyDMCAI`` (``origin/main`` @ ``4889de0``).

See ``docs/UNO_ERP_FIXES_TO_MYDMCAI_SPRINT_M12_ADOPTION_PLAN.md``.

- [x] **#1** Universal Invoice Attachment Inline Preview (Excel / Office / PDF) — ``AttachmentPreviewModal.tsx``
- [x] **#2** Test Client Lifecycle Auto-Cleanup — ``MyDmc.E2E.Tests/TestClientLifecycleHelper.cs``
- [x] **#3** Tour Import ``Adults = Pax`` Fallback — ``TourImportController.cs``
- [x] **#4** Route Guide Multi-Corridor Matcher (``HAMBER``, ``STRSTR``, ``STRDUS``, etc.) — ``TourRouteMatcherService.cs``
- [x] **#5** Sync Fetch Auth Interceptor & Global 401 Auto-Logout — ``AuthContext.tsx``
- [x] **#6** Mobile Login & iOS Safari ``16px`` / ``100dvh`` Hardening — ``globals.css``, ``login/page.tsx``
- [x] **#7** Operational Remarks Author Username Prefix (``before @``) — ``page.client.tsx``
- [x] **#8** Guide Excursion Sales Persistence (``SourceExcursionSalesSync``) — ``ExcursionSalesSyncService.cs``
- [x] **#9** Mobile Android/iOS Tour Detail & Project Detail Scrollable Tabs & Header KPI Fix — ``page.client.tsx``
"@
}

$wipState = if ($MarkWipAsDone) { "closed" } else { "open" }
$wipOpt = if ($MarkWipAsDone) { $optDone } else { $optReview }
Ensure-Issue -TargetState $wipState -TargetOption $wipOpt -Spec @{
    Title  = "[In Review] M12C-WIP-01: Projects Kanban Lane Movement & Tour Plan Export PDF/PNG (#10-#11 — Local WIP, E2E Ready)"
    Labels = @("enhancement", "priority:P0", "team:NebukadnezzarTeam", "agent:FSDeveloper", "agent:FrontendLeadDeveloper")
    Body   = @"
Both fixes are **implemented locally in ``MyDMCAI`` with multi-tenant Playwright E2E specs** (``8101``). Per Project Rule #2, close & mark ``Done`` via ``-MarkWipAsDone`` once committed and pushed to ``origin/main``.

- [x] **#10 Projects Kanban Board Lane Movement:** ``ProjectsController.cs`` (``PATCH /api/projects/{id}/status`` + cross-tenant validation + ``Guide`` ``403``), ``projects/page.tsx``, ``projects/[id]/page.client.tsx``, ``tests/e2e/projects-board-lane-movement.spec.ts``
- [x] **#11 Tour Plan Export Modal:** ``TourPlanExportModal.tsx`` (2800px wrapped ``dailyPlan`` Canvas + ``#mydmc-tour-plan-print-iframe`` A4 PDF), ``tests/e2e/tour-plan-export.spec.ts``
- [ ] Commit & push to ``origin/main`` (then run ``publish_sprint_m12c_to_github.ps1 -MarkWipAsDone``)
"@
}

# ==============================================================================
# PHASE 3: Create 6 Open Sprint M12C Issues (Tracks 1-4 Only — 26 SP)
# ==============================================================================
Write-Host "=== PHASE 3: Create 6 open [EPIC-M12C] issues (26 SP) ==="

$openSpecs = @(
    @{
        Title  = "[EPIC-M12C] UNO_ERP Operational Fixes Parity Pack (Tracks 1-4: Calendar Day Editor, Excursion Move/DnD, Services Date & Day/Night Selector)"
        Labels = @("epic", "enhancement", "priority:P0", "size:XL", "team:NebukadnezzarTeam", "agent:TechLead", "agent:ProductOwner")
        Body   = @"
Delivers the **4 remaining unimplemented fixes** from ``GErsenCelebi/UNO_ERP`` (``feature/modernization``, verified live on Pre-prod ``unodmc.runasp.net``) into **Sprint M12** (Milestone ``#$MilestoneNumber``) on **``MyDMC.ai``**.

*(Already-implemented fixes ``#1``-``#9`` are tracked closed as ``M12C-BASE-01``; local WIP ``#10``-``#11`` are tracked as ``M12C-WIP-01``.)*

**Full Spec:** ``docs/epics/EPIC_M12C_UNO_ERP_OPERATIONAL_FIXES_PARITY.md``
**Parity Audit:** ``docs/UNO_ERP_FIXES_TO_MYDMCAI_SPRINT_M12_ADOPTION_PLAN.md``

### Open Stories (26 SP)
- [ ] **M12-BE-03** (4 SP) — Track 1 BE: Daily-Plan Delete/Sync-Days API & Auto Stale-Day Trimming on ``PutTour``
- [ ] **M12-BE-04** (8 SP) — Tracks 2-4 BE: ``TourServices.TimeOfDay`` Migration, Atomic ``PATCH /api/tourservices/reschedule`` (Date + Day/Night), Date Mirroring/Defaulting & Sync Preservation
- [ ] **M12-FE-04** (4 SP) — Track 1 FE: ``TourItineraryDaysEditorModal.tsx`` & Auto-Trim Banner
- [ ] **M12-FE-05** (6 SP) — Tracks 2-4 FE: ``Move to:`` + DnD + Out-of-Range Strip, Services Date Coalescing & ``[Day | Night]`` Selector
- [ ] **M12-QA-04** (4 SP) — Cross-Tenant Isolation xUnit & 4 New Playwright E2E Parity Specs on ``8100``/``8101``

> Shares canonical ``TourServices.TimeOfDay`` with ``[EPIC-M12B]`` (#84-#87).
"@
    },
    @{
        Title  = "[Backend] M12-BE-03: Multi-Tenant Tour Calendar Daily-Plan Delete/Sync-Days API & Automatic Stale-Day Trimming on PutTour (Track 1)"
        Labels = @("backend", "enhancement", "priority:P0", "size:M", "team:NebukadnezzarTeam", "agent:TechLead", "agent:FSDeveloper")
        Body   = @"
Part of ``[EPIC-M12C]`` (**4 SP**). See ``docs/epics/EPIC_M12C_UNO_ERP_OPERATIONAL_FIXES_PARITY.md``.

- ``DELETE /api/tours/{tourId}/daily-plan/{dayNumber}?removeDayFromTour=false|true`` (tenant-scoped, ``Guide`` -> ``403``)
- ``POST /api/tours/{tourId}/daily-plan/sync-days`` (trim stale days where ``DayNumber > totalTourDays``)
- Automatic stale-day trimming inside ``ToursController.PutTour`` when tour dates shorten
"@
    },
    @{
        Title  = "[Backend] M12-BE-04: Multi-Tenant TourServices.TimeOfDay Migration, Atomic PATCH /api/tourservices/reschedule (Date + Day/Night), Date Mirroring/Defaulting & Sync Preservation (Tracks 2-4)"
        Labels = @("backend", "enhancement", "priority:P0", "size:M", "team:NebukadnezzarTeam", "agent:TechLead", "agent:FSDeveloper")
        Body   = @"
Part of ``[EPIC-M12C]`` (**8 SP**). See ``docs/epics/EPIC_M12C_UNO_ERP_OPERATIONAL_FIXES_PARITY.md``.

- Add ``TourService.TimeOfDay`` (``NVARCHAR(16) NULL``) + idempotent startup migration in ``Program.cs`` (shared with ``[EPIC-M12B]`` #84-#87)
- Preserve explicit ``TimeOfDay`` & default null excursion dates to ``tour.ArrivalDate.Date`` in ``ExcursionSalesSyncService.cs``
- Mirror ``ServiceDate`` / ``StartDate`` / ``EndDate`` / ``ServiceEndDate`` + normalize/sync ``TimeOfDay`` across sibling rows in ``TourServicesController.cs``
- Add/extend ``PATCH /api/tourservices/reschedule`` supporting ``targetDate``, ``timeOfDay``, or both (tenant-scoped, ``Guide`` -> ``403``)
"@
    },
    @{
        Title  = "[Frontend] M12-FE-04: Tour Calendar Inline Itinerary/Day Editor Modal (TourItineraryDaysEditorModal.tsx) & Auto-Trim Banner (Track 1)"
        Labels = @("frontend", "enhancement", "priority:P0", "size:M", "team:NebukadnezzarTeam", "agent:FrontendLeadDeveloper")
        Body   = @"
Part of ``[EPIC-M12C]`` (**4 SP**). See ``docs/epics/EPIC_M12C_UNO_ERP_OPERATIONAL_FIXES_PARITY.md``.

- Port ``TourItineraryDaysEditorModal.tsx`` into ``MyDmc.Web/src/components/route-plans/``
- Add toolbar ``Edit Itinerary / Days`` button, amber ``Trim Extra Days`` banner, and per-day Edit/Delete buttons in Grid & Timeline views
"@
    },
    @{
        Title  = "[Frontend] M12-FE-05: Calendar Excursion 1-Click Move to: + DnD + Out-of-Range Strip, Services Date Coalescing & [Day | Night] Selector (Tracks 2-4)"
        Labels = @("frontend", "enhancement", "priority:P0", "size:M", "team:NebukadnezzarTeam", "agent:FrontendLeadDeveloper")
        Body   = @"
Part of ``[EPIC-M12C]`` (**6 SP**). See ``docs/epics/EPIC_M12C_UNO_ERP_OPERATIONAL_FIXES_PARITY.md``.

- Services tab ``getServiceDetails``: coalesce ``serviceDate || startDate || serviceStartDate || tour.arrivalDate``, regex ``T(\d{2}):(\d{2})`` time parsing, Guide/Hotel coalescing, 4-date mirroring on save
- Calendar ``serviceIds`` tracking, Grid & Timeline ``Move to:`` dropdowns, DnD onto Day cards & Out-of-Range Excursions rescue strip
- ``inferExcursionTimeOfDay`` smart classifier (explicit -> ``DinnerProgramme`` / ``type`` -> Turkish/multilingual keywords incl. ``gec.`` -> ``>= 18:00``)
- Segmented ``[Day | Night]`` toggle on Calendar Grid/Timeline cards (``stopPropagation``) and Add/Edit Excursion modal
"@
    },
    @{
        Title  = "[QA] M12-QA-04: Cross-Tenant Isolation xUnit & 4 New Playwright E2E Parity Specs on 8100/8101 (Tracks 1-4)"
        Labels = @("qa-e2e", "priority:P0", "size:S", "team:NebukadnezzarTeam", "agent:QAManager")
        Body   = @"
Part of ``[EPIC-M12C]`` (**4 SP**). See ``docs/epics/EPIC_M12C_UNO_ERP_OPERATIONAL_FIXES_PARITY.md``.

- xUnit: cross-tenant ``404`` isolation, ``Guide`` ``403`` guards, sibling ``TimeOfDay`` sync, stale-day trim, ``ExcursionSalesSyncService`` preservation, ``ZeroHardcodedTenantBranchArchTests``
- 4 new Playwright E2E specs under ``tests/e2e/`` (against ``8100`` / ``8101``, full cleanup in ``finally``):
  - ``tour-calendar-itinerary-days-editor.spec.ts``
  - ``excursion-reschedule-dnd.spec.ts``
  - ``services-excursion-date-visibility.spec.ts``
  - ``excursion-day-night-selector.spec.ts``
"@
    }
)

foreach ($spec in $openSpecs) {
    Ensure-Issue -TargetState "open" -TargetOption $optReady -Spec $spec
}

Write-Host "Done."
