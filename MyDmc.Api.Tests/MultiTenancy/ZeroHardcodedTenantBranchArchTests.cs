using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    /// <summary>
    /// CI Anti-Coupling Gate (Issue #34 AC-1):
    /// Fails the build if any PlatformCore controller, service, or React component
    /// contains hardcoded tenant slug/ID conditionals (e.g. if (tenantSlug == "uno-dmc") or TenantId == 1).
    /// All tenant variation must flow through Layer-2 JSON overlays or Layer-3 Keyed-DI strategies.
    /// </summary>
    public class ZeroHardcodedTenantBranchArchTests
    {
        private static readonly Regex BannedTenantBranchRegex = new(
            @"(tenantSlug\s*==\s*[""']uno-dmc[""']|tenant\.slug\s*===?\s*[""']uno-dmc[""']|\bTenantId\s*==\s*1\b)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        [Fact]
        public void PlatformCore_Contains_Zero_Hardcoded_Tenant_Branches()
        {
            var repoRoot = FindRepoRoot();
            var scanTargets = new[]
            {
                (Path.Combine(repoRoot, "MyDmc.Api", "Controllers"), "*.cs"),
                (Path.Combine(repoRoot, "MyDmc.Api", "Services"), "*.cs"),
                (Path.Combine(repoRoot, "MyDmc.Web", "src", "app"), "*.tsx"),
                (Path.Combine(repoRoot, "MyDmc.Web", "src", "components"), "*.tsx")
            };

            var violations = new List<string>();
            foreach (var (dir, pattern) in scanTargets)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, pattern, SearchOption.AllDirectories))
                {
                    var lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var trimmed = lines[i].TrimStart();
                        if (trimmed.StartsWith("//") || trimmed.StartsWith("*")) continue;
                        var m = BannedTenantBranchRegex.Match(lines[i]);
                        if (m.Success)
                        {
                            violations.Add($"{Path.GetRelativePath(repoRoot, file)}:{i + 1} -> {m.Value}");
                        }
                    }
                }
            }

            Assert.True(
                violations.Count == 0,
                "Hardcoded tenant branch detected in PlatformCore! Move variation to Layer-2 JSON overlays or Layer-3 strategy bindings:\n" +
                string.Join("\n", violations));
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MyDmc.sln"))) return dir.FullName;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate MyDmc.sln repo root.");
        }
    }
}
