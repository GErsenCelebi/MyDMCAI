using Microsoft.AspNetCore.Rewrite;

namespace MyDmc.Gateway.Extensions
{
    /// <summary>
    /// Carries forward all Next.js 16 App Router static export RSC segment (.txt) and clean deep-link (.html)
    /// rewrite rules from MyDmc.Api Production 29112026 baseline (GAP-13).
    /// </summary>
    public static class NextJsStaticRewriteExtensions
    {
        public static RewriteOptions AddNextJs16StaticRewrites(this RewriteOptions options)
        {
            return options
                // Next.js 16 App Router RSC segment payloads (.txt)
                .AddRewrite(@"^guide/tours/([^/]+)/__next\.guide/tours/\$d\$tourId/__PAGE__\.txt$", "guide/tours/1/__next.guide/tours/$d$tourId/__PAGE__.txt", skipRemainingRules: true)
                .AddRewrite(@"^guide/tours/([^/]+)/__next\.guide/tours/\$d\$tourId\.txt$", "guide/tours/1/__next.guide/tours/$d$tourId.txt", skipRemainingRules: true)
                .AddRewrite(@"^guide/tours/([^/]+)/(__next\..*\.txt)$", "guide/tours/1/$2", skipRemainingRules: true)
                .AddRewrite(@"^guide/tours/([^/]+)\.txt$", "guide/tours/1.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id/tours/\$d\$tourId/__PAGE__\.txt$", "projects/1/tours/1/__next.projects/$d$id/tours/$d$tourId/__PAGE__.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id/tours/\$d\$tourId\.txt$", "projects/1/tours/1/__next.projects/$d$id/tours/$d$tourId.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id/tours\.txt$", "projects/1/tours/1/__next.projects/$d$id/tours.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/__next\.projects/\$d\$id\.txt$", "projects/1/tours/1/__next.projects/$d$id.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/(__next\..*\.txt)$", "projects/1/tours/1/$3", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)\.txt$", "projects/1/tours/1.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/__next\.projects/\$d\$id/__PAGE__\.txt$", "projects/1/__next.projects/$d$id/__PAGE__.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/__next\.projects/\$d\$id\.txt$", "projects/1/__next.projects/$d$id.txt", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/(__next\..*\.txt)$", "projects/1/$2", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)\.txt$", "projects/1.txt", skipRemainingRules: true)
                // Legacy Next.js RSC Data requests
                .AddRewrite(@"^_next/data/(.*)/guide/tours/([^/]+)\.txt$", "_next/data/$1/guide/tours/1.txt", skipRemainingRules: true)
                .AddRewrite(@"^_next/data/(.*)/projects/([^/]+)/tours/([^/]+)\.txt$", "_next/data/$1/projects/1/tours/1.txt", skipRemainingRules: true)
                .AddRewrite(@"^_next/data/(.*)/projects/([^/]+)\.txt$", "_next/data/$1/projects/1.txt", skipRemainingRules: true)
                // Clean HTML deep-link page loads (all 15 SPA routes)
                .AddRewrite(@"^login/?$", "login.html", skipRemainingRules: true)
                .AddRewrite(@"^dashboard/?$", "dashboard.html", skipRemainingRules: true)
                .AddRewrite(@"^dashboard/executive/?$", "dashboard/executive.html", skipRemainingRules: true)
                .AddRewrite(@"^guide/tours/([^/]+)/?$", "guide/tours/1.html", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/tours/([^/]+)/?$", "projects/1/tours/1.html", skipRemainingRules: true)
                .AddRewrite(@"^projects/([^/]+)/?$", "projects/1.html", skipRemainingRules: true)
                .AddRewrite(@"^master-data/?$", "master-data.html", skipRemainingRules: true)
                .AddRewrite(@"^tour-calendar/?$", "tour-calendar.html", skipRemainingRules: true)
                .AddRewrite(@"^tours/?$", "tours.html", skipRemainingRules: true)
                .AddRewrite(@"^projects/?$", "projects.html", skipRemainingRules: true)
                .AddRewrite(@"^finance/?$", "finance.html", skipRemainingRules: true)
                .AddRewrite(@"^bookings/?$", "bookings.html", skipRemainingRules: true)
                .AddRewrite(@"^settings/?$", "settings.html", skipRemainingRules: true)
                .AddRewrite(@"^reports/?$", "reports.html", skipRemainingRules: true)
                .AddRewrite(@"^audit-logs/?$", "audit-logs.html", skipRemainingRules: true);
        }
    }
}
