using System;
using System.IO;
using Xunit;

namespace MyDmc.Api.Tests.MultiTenancy
{
    public class MonsterAspDeploymentInvariantsTests
    {
        private static string RepoRoot()
            => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

        [Fact]
        public void MyDmcApi_Csproj_Enforces_Single_SpaBuildTarget_And_StaticWebAssets_Disabled()
        {
            var csprojPath = Path.Combine(RepoRoot(), "MyDmc.Api", "MyDmc.Api.csproj");
            var xml = File.ReadAllText(csprojPath);

            Assert.Contains("<StaticWebAssetsEnabled>false</StaticWebAssetsEnabled>", xml);
            Assert.Contains("BeforeTargets=\"BeforeBuild;ComputeFilesToPublish\"", xml);
            Assert.Contains("<SpaHasBuilt>true</SpaHasBuilt>", xml);
            Assert.Contains("CopyToPublishDirectory=\"PreserveNewest\"", xml);
            Assert.DoesNotContain("BeforeTargets=\"BeforePublish\"", xml);
        }

        [Fact]
        public void MonsterAsp_PublishProfile_Enforces_UntrustedCert_And_SiteRoot_Path()
        {
            var pubPath = Path.Combine(RepoRoot(), "MyDmc.Api", "Properties", "PublishProfiles", "MonsterASP_Modernized.pubxml");
            var xml = File.ReadAllText(pubPath);

            Assert.Contains("<AllowUntrustedCertificate>true</AllowUntrustedCertificate>", xml);
            Assert.Contains("<DeployIisAppPath>site84253</DeployIisAppPath>", xml);
            Assert.DoesNotContain("<DeployIisAppPath>site84253/wwwroot</DeployIisAppPath>", xml);
        }
    }
}
