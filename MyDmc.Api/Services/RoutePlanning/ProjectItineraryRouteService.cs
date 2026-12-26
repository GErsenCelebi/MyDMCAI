using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MyDmc.Api.Data;
using MyDmc.Api.Models;

namespace MyDmc.Api.Services.RoutePlanning
{
    public class ItineraryDayScheduleEntry
    {
        public int DayNumber { get; set; }
        public string Title { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string OvernightCity { get; set; } = string.Empty;
        public string MealsIncluded { get; set; } = "Breakfast";
        public string TransitLeg { get; set; } = string.Empty;
        public double DrivingHours { get; set; }
        public bool MandatoryRestStopInserted { get; set; }
        public string? RestStopLocation { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    public class ProjectItineraryImportPreviewItemDto
    {
        public ExtractedRouteDto Route { get; set; } = new();
        public bool RecommendedForProject { get; set; }
        public int ProjectMatchScore { get; set; }
        public string ProjectMatchReason { get; set; } = string.Empty;
        public List<string> MatchedProjectTourCodes { get; set; } = new();
        public bool AlreadyExistsInProject { get; set; }
        public int? ExistingItineraryId { get; set; }
    }

    public class ProjectItineraryImportPreviewResponseDto
    {
        public int ProjectId { get; set; }
        public string ProjectCode { get; set; } = string.Empty;
        public string SourceDocumentName { get; set; } = string.Empty;
        public string ExtractionSource { get; set; } = string.Empty;
        public int RoutesCount { get; set; }
        public int AnomalyCount { get; set; }
        public int RecommendedCount { get; set; }
        public List<ProjectItineraryImportPreviewItemDto> Items { get; set; } = new();
    }

    public class ProjectItineraryImportCommitRequest
    {
        public int ProjectId { get; set; }
        public bool CreateNewVersionIfExists { get; set; } = true;
        public List<ExtractedRouteDto> Routes { get; set; } = new();
    }

    public class ProjectItineraryImportCommitResultDto
    {
        public int ProjectId { get; set; }
        public int CreatedCount { get; set; }
        public int UpdatedCount { get; set; }
        public List<ProjectItinerary> Itineraries { get; set; } = new();
    }

    public class TourItineraryCandidateDto
    {
        public int ItineraryId { get; set; }
        public int ProjectId { get; set; }
        public string ProjectCode { get; set; } = string.Empty;
        public string ItineraryCode { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public int DurationNights { get; set; }
        public int DurationDays { get; set; }
        public string Season { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public bool IsPrimary { get; set; }
        public bool IsFromSameProject { get; set; }
        public bool IsCurrentlyLinked { get; set; }
        public string MatchMode { get; set; } = "Unmatched";
        public int ConfidenceScore { get; set; }
        public string MatchReason { get; set; } = string.Empty;
        public int DaysCount { get; set; }
        public List<ExtractedDayDto> PreviewDays { get; set; } = new();
    }

    public class TourItineraryCandidatesResponseDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public int ProjectId { get; set; }
        public string ProjectCode { get; set; } = string.Empty;
        public int TourNights { get; set; }
        public int TourDays { get; set; }
        public int? OriginItineraryId { get; set; }
        public bool IncludeAllProjects { get; set; }
        public int SameProjectItinerariesCount { get; set; }
        public int TotalAvailableCount { get; set; }
        public List<TourItineraryCandidateDto> Candidates { get; set; } = new();
    }

    public class ApplyItineraryToTourRequest
    {
        public string? MatchMode { get; set; } // Auto | Forward | Reversed
        public bool ForceOverwriteManualEdits { get; set; }
    }

    public class ApplyItineraryToTourResultDto
    {
        public int TourId { get; set; }
        public string TourCode { get; set; } = string.Empty;
        public int ItineraryId { get; set; }
        public string ItineraryCode { get; set; } = string.Empty;
        public string ItineraryTitle { get; set; } = string.Empty;
        public string MatchMode { get; set; } = "Exact";
        public int AppliedDaysCount { get; set; }
        public int PreservedManualDaysCount { get; set; }
        public int TourServicesMutatedCount { get; set; }
    }

    /// <summary>
    /// Bridges Route-Guide files (.xlsx, .csv, .jpeg, .pdf, .docx) into editable ProjectItineraries
    /// and matches/applies ProjectItineraries onto Tours' TourDailyPlans with snapshot isolation
    /// and zero TourServices financial mutation.
    /// </summary>
    public class ProjectItineraryRouteService
    {
        private readonly MyDmcDbContext _db;
        private readonly RouteGuideExtractorService _extractor;

        private static readonly JsonSerializerOptions PascalJsonOpts = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };

        public ProjectItineraryRouteService(MyDmcDbContext db, RouteGuideExtractorService extractor)
        {
            _db = db;
            _extractor = extractor;
        }

        public async Task<ProjectItineraryImportPreviewResponseDto> PreviewImportFromRouteGuideAsync(
            int projectId,
            string fileName,
            byte[] fileBytes,
            CancellationToken ct = default)
        {
            var project = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct)
                ?? throw new InvalidOperationException($"Project #{projectId} not found.");

            var extraction = await _extractor.ExtractAndPersistAsync(fileName, fileBytes, persistTemplates: false, ct);

            var projectTours = await _db.Tours.AsNoTracking()
                .Where(t => t.ProjectId == projectId)
                .ToListAsync(ct);

            var existingItineraries = await _db.ProjectItineraries.AsNoTracking()
                .Where(i => i.ProjectId == projectId)
                .ToListAsync(ct);

            // Pre-compute corridor hints from ProjectCode / Description
            string projectHintText = $"{TourRouteMatcherService.RepairMojibake(project.ProjectCode)} {TourRouteMatcherService.RepairMojibake(project.Description)}";
            var (projOrig, projDest) = TourRouteMatcherService.ExtractEuCorridorFromText(projectHintText);

            var items = new List<ProjectItineraryImportPreviewItemDto>();
            foreach (var r in extraction.Routes)
            {
                string rOrig = TourRouteMatcherService.NormalizeAirport(r.OriginIata);
                string rDest = TourRouteMatcherService.NormalizeAirport(r.DestinationIata);
                string sheetOrCode = !string.IsNullOrWhiteSpace(r.SheetName) ? r.SheetName! : StripDurationAndVersionSuffix(r.RouteCode);
                int effectiveRouteNights = (r.HasAnomalyFlag && r.AnomalySuggestedNights.HasValue)
                    ? r.AnomalySuggestedNights.Value
                    : (r.Nights > 0 ? r.Nights : Math.Max(1, r.DaysList.Count - 1));

                int bestScore = 0;
                var reasons = new List<string>();
                var matchedTourCodes = new List<string>();

                // 1. Score directly against ProjectCode / Project Description
                int projCodeStrength = TourRouteMatcherService.GetSheetNameTourCodeMatchStrength(project.ProjectCode, sheetOrCode);
                if (projCodeStrength > 0)
                {
                    bestScore = Math.Max(bestScore, projCodeStrength == 2 ? 100 : 94);
                    reasons.Add($"Matches Project code '{project.ProjectCode}'");
                }
                else if (!string.IsNullOrEmpty(projOrig) && !string.IsNullOrEmpty(projDest))
                {
                    if (projOrig == rOrig && projDest == rDest)
                    {
                        bestScore = Math.Max(bestScore, 96);
                        reasons.Add($"Project corridor {projOrig}→{projDest}");
                    }
                    else if (projOrig == rDest && projDest == rOrig)
                    {
                        bestScore = Math.Max(bestScore, 82);
                        reasons.Add($"Reverse of Project corridor {projOrig}→{projDest}");
                    }
                }

                // 2. Score against child Tours in this Project
                foreach (var tour in projectTours)
                {
                    int tourNights = Math.Max(1, (tour.EndDate.Date - tour.ArrivalDate.Date).Days);
                    int nDiff = Math.Abs(effectiveRouteNights - tourNights);
                    int sheetStrength = TourRouteMatcherService.GetSheetNameTourCodeMatchStrength(tour.TourCode, sheetOrCode);
                    if (sheetStrength > 0)
                    {
                        int s = sheetStrength == 2 ? (nDiff == 0 ? 100 : 92) : (nDiff == 0 ? 96 : 88);
                        if (s > bestScore) bestScore = s;
                        if (matchedTourCodes.Count < 6 && !matchedTourCodes.Contains(tour.TourCode))
                            matchedTourCodes.Add(tour.TourCode);
                        continue;
                    }

                    var (tOrig, tDest, _) = TourRouteMatcherService.ResolveTourCorridor(tour);
                    if (!string.IsNullOrEmpty(tOrig) && !string.IsNullOrEmpty(tDest))
                    {
                        if (tOrig == rOrig && tDest == rDest && nDiff <= 2)
                        {
                            int s = nDiff == 0 ? 95 : 85;
                            if (s > bestScore) bestScore = s;
                            if (matchedTourCodes.Count < 6 && !matchedTourCodes.Contains(tour.TourCode))
                                matchedTourCodes.Add(tour.TourCode);
                        }
                        else if (tOrig == rDest && tDest == rOrig && nDiff <= 2)
                        {
                            int s = nDiff == 0 ? 80 : 72;
                            if (s > bestScore) bestScore = s;
                            if (matchedTourCodes.Count < 6 && !matchedTourCodes.Contains(tour.TourCode))
                                matchedTourCodes.Add(tour.TourCode);
                        }
                    }
                }

                if (matchedTourCodes.Count > 0)
                {
                    reasons.Add($"Matches {matchedTourCodes.Count} project tour(s): {string.Join(", ", matchedTourCodes.Take(3))}");
                }

                string targetCode = Truncate(string.IsNullOrWhiteSpace(r.RouteCode) ? $"{rOrig}{rDest}" : r.RouteCode.Trim().ToUpperInvariant(), 50);
                var existing = existingItineraries.FirstOrDefault(e =>
                    e.ItineraryCode.Equals(targetCode, StringComparison.OrdinalIgnoreCase));

                items.Add(new ProjectItineraryImportPreviewItemDto
                {
                    Route = r,
                    RecommendedForProject = bestScore > 0,
                    ProjectMatchScore = Math.Min(100, bestScore),
                    ProjectMatchReason = reasons.Count > 0
                        ? string.Join(" • ", reasons)
                        : "Available for manual import into this project.",
                    MatchedProjectTourCodes = matchedTourCodes,
                    AlreadyExistsInProject = existing != null,
                    ExistingItineraryId = existing?.Id
                });
            }

            items = items
                .OrderByDescending(i => i.RecommendedForProject)
                .ThenByDescending(i => i.ProjectMatchScore)
                .ThenBy(i => i.Route.RouteCode)
                .ToList();

            return new ProjectItineraryImportPreviewResponseDto
            {
                ProjectId = project.Id,
                ProjectCode = TourRouteMatcherService.RepairMojibake(project.ProjectCode),
                SourceDocumentName = extraction.SourceDocumentName,
                ExtractionSource = extraction.ExtractionSource,
                RoutesCount = extraction.RoutesCount,
                AnomalyCount = extraction.AnomalyCount,
                RecommendedCount = items.Count(i => i.RecommendedForProject),
                Items = items
            };
        }

        public async Task<ProjectItineraryImportCommitResultDto> CommitImportedRoutesAsync(
            int projectId,
            List<ExtractedRouteDto> selectedRoutes,
            bool createNewVersionIfExists = true,
            CancellationToken ct = default)
        {
            var project = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct)
                ?? throw new InvalidOperationException($"Project #{projectId} not found.");

            var existingInProject = await _db.ProjectItineraries
                .Where(i => i.ProjectId == projectId)
                .ToListAsync(ct);

            var existingCodes = existingInProject
                .Select(i => i.ItineraryCode)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            bool hasPrimary = existingInProject.Any(i => i.IsPrimary);
            int createdCount = 0;
            int updatedCount = 0;
            var affected = new List<ProjectItinerary>();

            foreach (var r in selectedRoutes ?? new List<ExtractedRouteDto>())
            {
                int actualDays = r.DaysList.Count > 0 ? r.DaysList.Count : Math.Max(1, r.Days);
                int effectiveNights = (r.HasAnomalyFlag && r.AnomalySuggestedNights.HasValue)
                    ? r.AnomalySuggestedNights.Value
                    : (r.Nights > 0 && (r.DaysList.Count == 0 || Math.Abs(r.Nights - (actualDays - 1)) <= 1)
                        ? r.Nights
                        : Math.Max(0, actualDays - 1));

                var schedule = ConvertExtractedDaysToSchedule(r.DaysList);
                string daysJson = JsonSerializer.Serialize(schedule, PascalJsonOpts);
                string baseCode = Truncate(
                    string.IsNullOrWhiteSpace(r.RouteCode)
                        ? $"{r.OriginIata}{r.DestinationIata}"
                        : r.RouteCode.Trim().ToUpperInvariant(),
                    50);
                string cleanTitle = Truncate(TourRouteMatcherService.RepairMojibake(r.Title), 255);
                if (string.IsNullOrWhiteSpace(cleanTitle)) cleanTitle = $"{r.OriginIata} → {r.DestinationIata}";
                string destination = Truncate(
                    TourRouteMatcherService.RepairMojibake(string.IsNullOrWhiteSpace(r.MainCorridor) ? cleanTitle : r.MainCorridor),
                    255);
                string season = r.SeasonYear > 2000 ? $"Season {r.SeasonYear}" : "All Year";

                var existing = existingInProject.FirstOrDefault(e =>
                    e.ItineraryCode.Equals(baseCode, StringComparison.OrdinalIgnoreCase));

                if (existing != null && !createNewVersionIfExists)
                {
                    // Update definition for future tours only — never touch existing TourDailyPlans!
                    existing.Title = cleanTitle;
                    existing.Destination = destination;
                    existing.DurationDays = actualDays;
                    existing.DurationNights = effectiveNights;
                    existing.Season = season;
                    existing.Description = $"Imported from {r.SourceDocumentName} ({r.OriginIata}→{r.DestinationIata}).";
                    existing.DaysJson = daysJson;
                    existing.UpdatedAt = DateTime.UtcNow;
                    updatedCount++;
                    affected.Add(existing);
                }
                else
                {
                    string finalCode = baseCode;
                    string finalTitle = cleanTitle;
                    if (existing != null && createNewVersionIfExists)
                    {
                        int version = 2;
                        string candidate;
                        do
                        {
                            string suffix = $"-V{version}";
                            string stem = baseCode.Length + suffix.Length > 50
                                ? baseCode[..(50 - suffix.Length)]
                                : baseCode;
                            candidate = $"{stem}{suffix}";
                            version++;
                        } while (existingCodes.Contains(candidate));

                        finalCode = candidate;
                        finalTitle = Truncate($"{cleanTitle} (v{version - 1})", 255);
                    }

                    existingCodes.Add(finalCode);
                    var created = new ProjectItinerary
                    {
                        ProjectId = project.Id,
                        Title = finalTitle,
                        ItineraryCode = finalCode,
                        Destination = destination,
                        DurationDays = actualDays,
                        DurationNights = effectiveNights,
                        Season = season,
                        TargetPax = 35,
                        Status = "Active",
                        IsPrimary = !hasPrimary && existingInProject.Count == 0 && affected.Count == 0,
                        Description = $"Imported from {r.SourceDocumentName} ({r.OriginIata}→{r.DestinationIata}).",
                        DaysJson = daysJson,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    if (created.IsPrimary) hasPrimary = true;

                    _db.ProjectItineraries.Add(created);
                    existingInProject.Add(created);
                    createdCount++;
                    affected.Add(created);
                }
            }

            await _db.SaveChangesAsync(ct);

            return new ProjectItineraryImportCommitResultDto
            {
                ProjectId = project.Id,
                CreatedCount = createdCount,
                UpdatedCount = updatedCount,
                Itineraries = affected
            };
        }

        public async Task<TourItineraryCandidatesResponseDto> GetItineraryCandidatesForTourAsync(
            int tourId,
            bool includeAllProjects = false,
            CancellationToken ct = default)
        {
            var tour = await _db.Tours.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tourId, ct)
                ?? throw new InvalidOperationException($"Tour #{tourId} not found.");

            var projectsMap = await _db.Projects.AsNoTracking()
                .ToDictionaryAsync(p => p.Id, p => TourRouteMatcherService.RepairMojibake(p.ProjectCode), ct);

            int sameProjectCount = await _db.ProjectItineraries.AsNoTracking()
                .CountAsync(i => i.ProjectId == tour.ProjectId, ct);
            int totalCount = await _db.ProjectItineraries.AsNoTracking().CountAsync(ct);

            var query = _db.ProjectItineraries.AsNoTracking().AsQueryable();
            if (!includeAllProjects)
            {
                query = query.Where(i => i.ProjectId == tour.ProjectId);
            }

            var itineraries = await query
                .OrderByDescending(i => i.ProjectId == tour.ProjectId)
                .ThenByDescending(i => i.IsPrimary)
                .ThenByDescending(i => i.UpdatedAt)
                .ToListAsync(ct);

            int tourNights = Math.Max(1, (tour.EndDate.Date - tour.ArrivalDate.Date).Days);
            int tourDays = tourNights + 1;
            var (origIata, destIata, _) = TourRouteMatcherService.ResolveTourCorridor(tour);

            var candidates = new List<TourItineraryCandidateDto>();
            foreach (var itn in itineraries)
            {
                var schedule = ParseItineraryDays(itn.DaysJson);
                int itnDays = itn.DurationDays > 0 ? itn.DurationDays : Math.Max(1, schedule.Count);
                int itnNights = itn.DurationNights > 0 ? itn.DurationNights : Math.Max(0, itnDays - 1);
                int effDiff = Math.Abs(itnNights - tourNights);

                string baseCode = StripDurationAndVersionSuffix(itn.ItineraryCode);
                string hintText = $"{itn.Destination} {itn.Title} {itn.ItineraryCode}";
                var (itnOrig, itnDest) = TourRouteMatcherService.ExtractEuCorridorFromText(hintText);
                if ((string.IsNullOrEmpty(itnOrig) || string.IsNullOrEmpty(itnDest)) && baseCode.Length >= 6)
                {
                    var (cO, cD) = TourRouteMatcherService.ExtractIataPairFromText($"{baseCode[..3]}->{baseCode.Substring(3, 3)}");
                    if (!string.IsNullOrEmpty(cO) && !string.IsNullOrEmpty(cD))
                    {
                        itnOrig = cO;
                        itnDest = cD;
                    }
                }

                bool sameProject = itn.ProjectId == tour.ProjectId;
                int sameProjectBonus = sameProject ? 4 : 0;

                int rawScore = 0;
                string mode = "Unmatched";
                string reason = sameProject
                    ? "Itinerary in same project (manual selection available)."
                    : "Cross-project itinerary available for manual selection.";

                // Tier 0: TourCode <-> ItineraryCode token/sheet match
                int codeStrength = TourRouteMatcherService.GetSheetNameTourCodeMatchStrength(tour.TourCode, baseCode);
                if (codeStrength > 0)
                {
                    int baseScore = codeStrength == 2 ? 120 : 114;
                    if (effDiff == 0)
                    {
                        rawScore = baseScore + 10 + sameProjectBonus;
                        mode = "Exact";
                        reason = $"TourCode '{tour.TourCode}' matches itinerary code '{itn.ItineraryCode}' ({itnNights}N/{itnDays}D exact duration).";
                    }
                    else
                    {
                        rawScore = Math.Max(82, baseScore - (effDiff * 4)) + sameProjectBonus;
                        mode = "Adapted";
                        reason = $"TourCode '{tour.TourCode}' matches itinerary '{itn.ItineraryCode}', adapted from {itnNights}N to {tourNights}N (±{effDiff}N).";
                    }
                }
                else if (!string.IsNullOrEmpty(origIata) && !string.IsNullOrEmpty(destIata)
                         && !string.IsNullOrEmpty(itnOrig) && !string.IsNullOrEmpty(itnDest))
                {
                    if (itnOrig == origIata && itnDest == destIata && effDiff == 0)
                    {
                        rawScore = 99 + sameProjectBonus;
                        mode = "Exact";
                        reason = $"Exact corridor ({origIata}→{destIata}) and duration ({tourNights}N/{tourDays}D) match.";
                    }
                    else if (itnOrig == origIata && itnDest == destIata && effDiff <= 3)
                    {
                        rawScore = 84 - (effDiff * 4) + sameProjectBonus;
                        mode = "Adapted";
                        reason = $"Corridor ({origIata}→{destIata}) adapted from {itnNights}N to {tourNights}N (±{effDiff}N).";
                    }
                    else if (itnOrig == destIata && itnDest == origIata && effDiff <= 3)
                    {
                        rawScore = (effDiff == 0 ? 90 : 82 - (effDiff * 3)) + sameProjectBonus;
                        mode = "Reversed";
                        reason = $"Reverse corridor ({itnOrig}→{itnDest}) inverted to {origIata}→{destIata}.";
                    }
                }

                var previewDays = AdaptScheduleToExtractedDays(schedule, tourDays, mode);

                candidates.Add(new TourItineraryCandidateDto
                {
                    ItineraryId = itn.Id,
                    ProjectId = itn.ProjectId,
                    ProjectCode = projectsMap.GetValueOrDefault(itn.ProjectId, $"Project #{itn.ProjectId}"),
                    ItineraryCode = TourRouteMatcherService.RepairMojibake(itn.ItineraryCode),
                    Title = TourRouteMatcherService.RepairMojibake(itn.Title),
                    Destination = TourRouteMatcherService.RepairMojibake(itn.Destination),
                    DurationNights = itnNights,
                    DurationDays = itnDays,
                    Season = TourRouteMatcherService.RepairMojibake(itn.Season),
                    Status = itn.Status,
                    IsPrimary = itn.IsPrimary,
                    IsFromSameProject = sameProject,
                    IsCurrentlyLinked = tour.OriginItineraryId.HasValue && tour.OriginItineraryId.Value == itn.Id,
                    MatchMode = mode,
                    ConfidenceScore = Math.Min(100, rawScore),
                    MatchReason = reason,
                    DaysCount = schedule.Count,
                    PreviewDays = previewDays
                });
            }

            candidates = candidates
                .OrderByDescending(c => c.IsCurrentlyLinked)
                .ThenByDescending(c => c.ConfidenceScore)
                .ThenByDescending(c => c.IsFromSameProject)
                .ThenByDescending(c => c.IsPrimary)
                .ToList();

            return new TourItineraryCandidatesResponseDto
            {
                TourId = tour.Id,
                TourCode = tour.TourCode,
                ProjectId = tour.ProjectId,
                ProjectCode = projectsMap.GetValueOrDefault(tour.ProjectId, $"Project #{tour.ProjectId}"),
                TourNights = tourNights,
                TourDays = tourDays,
                OriginItineraryId = tour.OriginItineraryId,
                IncludeAllProjects = includeAllProjects,
                SameProjectItinerariesCount = sameProjectCount,
                TotalAvailableCount = totalCount,
                Candidates = candidates
            };
        }

        public async Task<ApplyItineraryToTourResultDto> ApplyItineraryToTourDailyPlanAsync(
            int tourId,
            int itineraryId,
            string? matchModeOverride = null,
            bool forceOverwriteManualEdits = false,
            string updatedBy = "ItineraryMatcher",
            CancellationToken ct = default)
        {
            var tour = await _db.Tours.FirstOrDefaultAsync(t => t.Id == tourId, ct)
                ?? throw new InvalidOperationException($"Tour #{tourId} not found.");
            var itinerary = await _db.ProjectItineraries.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itineraryId, ct)
                ?? throw new InvalidOperationException($"ProjectItinerary #{itineraryId} not found.");

            int tourNights = Math.Max(1, (tour.EndDate.Date - tour.ArrivalDate.Date).Days);
            int tourDays = tourNights + 1;
            var schedule = ParseItineraryDays(itinerary.DaysJson);
            if (schedule.Count == 0)
            {
                throw new InvalidOperationException($"ProjectItinerary '{itinerary.ItineraryCode}' has no daily schedule days to apply.");
            }

            string resolvedMode = ResolveApplyMode(tour, itinerary, schedule.Count, matchModeOverride);
            var adaptedDays = AdaptScheduleToExtractedDays(schedule, tourDays, resolvedMode);

            var existingDays = await _db.TourDailyPlans
                .Where(d => d.TourId == tour.Id)
                .ToListAsync(ct);

            int applied = 0;
            int preserved = 0;
            DateTime startDate = tour.ArrivalDate.Date;

            foreach (var dayDto in adaptedDays)
            {
                DateTime planDate = startDate.AddDays(dayDto.DayNumber - 1);
                var existing = existingDays.FirstOrDefault(e => e.DayNumber == dayDto.DayNumber);
                if (existing != null)
                {
                    if (existing.IsManuallyEdited && !forceOverwriteManualEdits)
                    {
                        preserved++;
                        continue;
                    }

                    existing.PlanDate = planDate;
                    existing.FromCity = dayDto.FromCity;
                    existing.ToCity = dayDto.ToCity;
                    existing.OvernightCity = dayDto.OvernightCity;
                    existing.RouteSegment = dayDto.RouteSegment;
                    existing.ProgramContent = dayDto.ProgramContent;
                    existing.ActivityType = dayDto.ActivityType;
                    existing.SourceTemplateId = null;
                    existing.MatchMode = resolvedMode;
                    existing.IsManuallyEdited = forceOverwriteManualEdits ? false : existing.IsManuallyEdited;
                    existing.UpdatedAtUtc = DateTime.UtcNow;
                    existing.UpdatedBy = updatedBy;
                    applied++;
                }
                else
                {
                    _db.TourDailyPlans.Add(new TourDailyPlan
                    {
                        TourId = tour.Id,
                        DayNumber = dayDto.DayNumber,
                        PlanDate = planDate,
                        FromCity = dayDto.FromCity,
                        ToCity = dayDto.ToCity,
                        OvernightCity = dayDto.OvernightCity,
                        RouteSegment = dayDto.RouteSegment,
                        ProgramContent = dayDto.ProgramContent,
                        ActivityType = dayDto.ActivityType,
                        SourceTemplateId = null,
                        MatchMode = resolvedMode,
                        IsManuallyEdited = false,
                        UpdatedAtUtc = DateTime.UtcNow,
                        UpdatedBy = updatedBy
                    });
                    applied++;
                }
            }

            var staleDays = existingDays
                .Where(e => e.DayNumber > tourDays && (!e.IsManuallyEdited || forceOverwriteManualEdits))
                .ToList();
            if (staleDays.Count > 0)
            {
                _db.TourDailyPlans.RemoveRange(staleDays);
            }

            // Link tour to snapshot source itinerary (NEVER modifies TourServices!)
            tour.OriginItineraryId = itinerary.Id;

            await _db.SaveChangesAsync(ct);

            return new ApplyItineraryToTourResultDto
            {
                TourId = tour.Id,
                TourCode = tour.TourCode,
                ItineraryId = itinerary.Id,
                ItineraryCode = TourRouteMatcherService.RepairMojibake(itinerary.ItineraryCode),
                ItineraryTitle = TourRouteMatcherService.RepairMojibake(itinerary.Title),
                MatchMode = resolvedMode,
                AppliedDaysCount = applied,
                PreservedManualDaysCount = preserved,
                TourServicesMutatedCount = 0
            };
        }

        private static string ResolveApplyMode(
            Tour tour,
            ProjectItinerary itinerary,
            int scheduleDaysCount,
            string? matchModeOverride)
        {
            if (string.Equals(matchModeOverride, "Reversed", StringComparison.OrdinalIgnoreCase))
                return "Reversed";
            if (string.Equals(matchModeOverride, "Forward", StringComparison.OrdinalIgnoreCase))
            {
                int nights = Math.Max(1, (tour.EndDate.Date - tour.ArrivalDate.Date).Days);
                return scheduleDaysCount == nights + 1 ? "Exact" : "Adapted";
            }

            int tourNights = Math.Max(1, (tour.EndDate.Date - tour.ArrivalDate.Date).Days);
            int itnNights = itinerary.DurationNights > 0 ? itinerary.DurationNights : Math.Max(0, scheduleDaysCount - 1);
            string baseCode = StripDurationAndVersionSuffix(itinerary.ItineraryCode);
            if (TourRouteMatcherService.GetSheetNameTourCodeMatchStrength(tour.TourCode, baseCode) > 0)
            {
                return itnNights == tourNights ? "Exact" : "Adapted";
            }

            var (tOrig, tDest, _) = TourRouteMatcherService.ResolveTourCorridor(tour);
            var (iOrig, iDest) = TourRouteMatcherService.ExtractEuCorridorFromText($"{itinerary.Destination} {itinerary.Title} {itinerary.ItineraryCode}");
            if (!string.IsNullOrEmpty(tOrig) && !string.IsNullOrEmpty(tDest)
                && !string.IsNullOrEmpty(iOrig) && !string.IsNullOrEmpty(iDest)
                && iOrig == tDest && iDest == tOrig)
            {
                return "Reversed";
            }

            return itnNights == tourNights ? "Exact" : "Adapted";
        }

        internal static List<ItineraryDayScheduleEntry> ParseItineraryDays(string? daysJson)
        {
            if (string.IsNullOrWhiteSpace(daysJson)) return new List<ItineraryDayScheduleEntry>();
            try
            {
                var parsed = JsonSerializer.Deserialize<List<ItineraryDayScheduleEntry>>(daysJson, PascalJsonOpts);
                return (parsed ?? new List<ItineraryDayScheduleEntry>())
                    .OrderBy(d => d.DayNumber)
                    .ToList();
            }
            catch
            {
                return new List<ItineraryDayScheduleEntry>();
            }
        }

        internal static List<ExtractedDayDto> AdaptScheduleToExtractedDays(
            List<ItineraryDayScheduleEntry> schedule,
            int targetDays,
            string matchMode)
        {
            if (schedule.Count == 0) return new List<ExtractedDayDto>();
            int total = schedule.Count;
            var rawDtos = schedule.Select(d =>
            {
                string transit = !string.IsNullOrWhiteSpace(d.TransitLeg)
                    ? d.TransitLeg
                    : (!string.IsNullOrWhiteSpace(d.Title) ? d.Title : d.City);
                var parts = transit.Split(new[] { "-->", "->", "→", "–", "—" }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                string fromCity = parts.Length > 0 ? parts[0] : (string.IsNullOrWhiteSpace(d.City) ? transit : d.City);
                string toCity = parts.Length > 1 ? parts[^1] : (string.IsNullOrWhiteSpace(d.City) ? fromCity : d.City);
                string overnight = string.IsNullOrWhiteSpace(d.OvernightCity) || d.OvernightCity == "-"
                    ? (d.DayNumber == total ? "Return Flight" : toCity)
                    : d.OvernightCity;
                string seg = !string.IsNullOrWhiteSpace(d.Title) ? d.Title : transit;
                return new ExtractedDayDto
                {
                    DayNumber = d.DayNumber,
                    FromCity = fromCity,
                    ToCity = toCity,
                    OvernightCity = overnight,
                    RouteSegment = seg.Length > 240 ? seg[..240] : seg,
                    ProgramContent = !string.IsNullOrWhiteSpace(d.Description) ? d.Description : seg,
                    ActivityType = d.DayNumber == 1 ? "Arrival" : (d.DayNumber == total ? "Departure" : "Transfer & Sightseeing")
                };
            }).ToList();

            var syntheticTemplate = new RoutePlanTemplate
            {
                DaysJson = JsonSerializer.Serialize(rawDtos, PascalJsonOpts)
            };
            return TourRouteMatcherService.AdaptTemplateDays(syntheticTemplate, Math.Max(2, targetDays), matchMode);
        }

        internal static List<ItineraryDayScheduleEntry> ConvertExtractedDaysToSchedule(List<ExtractedDayDto>? days)
        {
            var result = new List<ItineraryDayScheduleEntry>();
            if (days == null) return result;
            foreach (var d in days.OrderBy(x => x.DayNumber))
            {
                result.Add(new ItineraryDayScheduleEntry
                {
                    DayNumber = d.DayNumber,
                    Title = !string.IsNullOrWhiteSpace(d.RouteSegment) ? d.RouteSegment : $"{d.FromCity} → {d.ToCity}",
                    City = !string.IsNullOrWhiteSpace(d.ToCity) && !d.ToCity.Equals("İstanbul", StringComparison.OrdinalIgnoreCase)
                        ? d.ToCity
                        : d.FromCity,
                    OvernightCity = d.OvernightCity == "Return Flight" ? "-" : d.OvernightCity,
                    MealsIncluded = d.DayNumber == 1 ? "Dinner" : "Breakfast",
                    TransitLeg = d.RouteSegment,
                    Description = !string.IsNullOrWhiteSpace(d.ProgramContent) ? d.ProgramContent : d.RouteSegment
                });
            }
            return result;
        }

        internal static string StripDurationAndVersionSuffix(string? code)
        {
            if (string.IsNullOrWhiteSpace(code)) return string.Empty;
            string s = code.Trim().ToUpperInvariant();
            s = Regex.Replace(s, @"-(?:V\d+|\d+N)$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"-(?:V\d+|\d+N)$", "", RegexOptions.IgnoreCase);
            return s;
        }

        private static string Truncate(string? value, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var t = value.Trim();
            return t.Length > maxLen ? t[..maxLen] : t;
        }
    }
}
