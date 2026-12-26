using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    /// <summary>
    /// CI Static Security Gate (Issue #5 AC-2):
    /// Fails if any runtime code under MyDmc.Api/Controllers or MyDmc.Api/Services
    /// bypasses Ring 3 TenantDapperGuard using raw EF SQL or SqlCommand APIs.
    /// </summary>
    public class BanUnguardedExecuteSqlRawTests
    {
        private static readonly Regex BannedRawSqlRegex = new(
            @"\b(ExecuteSqlRaw|ExecuteSqlRawAsync|ExecuteSqlInterpolated|ExecuteSqlInterpolatedAsync|FromSqlRaw|FromSqlInterpolated|new\s+SqlCommand)\b",
            RegexOptions.Compiled);

        [Fact]
        public void Runtime_Controllers_And_Services_Contain_Zero_Unguarded_RawSql()
        {
            var apiRoot = FindMyDmcApiRoot();
            var scanDirs = new[]
            {
                Path.Combine(apiRoot, "Controllers"),
                Path.Combine(apiRoot, "Services")
            };

            var violations = new List<string>();
            foreach (var dir in scanDirs)
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
                {
                    var lines = File.ReadAllLines(file);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var trimmed = lines[i].TrimStart();
                        if (trimmed.StartsWith("//")) continue;
                        var m = BannedRawSqlRegex.Match(lines[i]);
                        if (m.Success)
                        {
                            violations.Add($"{Path.GetRelativePath(apiRoot, file)}:{i + 1} -> {m.Value}");
                        }
                    }
                }
            }

            Assert.True(
                violations.Count == 0,
                "Unguarded raw SQL detected in runtime code! Route all raw SQL through ITenantDapperGuard:\n" +
                string.Join("\n", violations));
        }

        private static string FindMyDmcApiRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "MyDmc.Api");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "MyDmc.Api.csproj")))
                {
                    return candidate;
                }
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate MyDmc.Api root directory from test runner path.");
        }
    }
}
