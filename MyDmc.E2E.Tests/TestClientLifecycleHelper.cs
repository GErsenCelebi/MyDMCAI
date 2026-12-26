using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace MyDmc.E2E.Tests
{
    internal static class TestClientLifecycleHelper
    {
        private const string AdminEmail = "gersencelebi@gmail.com";
        private const string AdminPassword = "FenerliErsen@1907";

        public static string ApiUrl
        {
            get
            {
                var url = (Environment.GetEnvironmentVariable("UNO_API_URL") ?? "http://127.0.0.1:8001/api").TrimEnd('/');
                EnsureNotProduction(url);
                return url;
            }
        }

        public static string UiUrl
        {
            get
            {
                var url = (Environment.GetEnvironmentVariable("UNO_UI_URL") ?? "http://127.0.0.1:8000").TrimEnd('/');
                EnsureNotProduction(url);
                return url;
            }
        }

        private static void EnsureNotProduction(string url)
        {
            if (url.Contains("uno-dmc.cz", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Refusing to run E2E test against Production URL: {url}");
            }
        }

        public static async Task<HttpClient> CreateAuthenticatedClientAsync()
        {
            var http = new HttpClient();
            var loginPayload = new { email = AdminEmail, password = AdminPassword };
            var res = await http.PostAsync(
                $"{ApiUrl}/auth/login",
                new StringContent(JsonSerializer.Serialize(loginPayload), Encoding.UTF8, "application/json"));
            res.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var token = doc.RootElement.GetProperty("token").GetString();
            if (!string.IsNullOrWhiteSpace(token))
            {
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                http.DefaultRequestHeaders.Add("X-Auth-Token", token);
            }
            return http;
        }

        public static async Task<(int Id, string Name)> CreateTestClientAsync(
            HttpClient http,
            string prefix,
            string location = "Test City")
        {
            var name = $"{prefix} {Guid.NewGuid().ToString()[..6]}";
            var payload = new
            {
                name,
                location,
                email = $"{Guid.NewGuid().ToString("N")[..8]}@test.local"
            };
            var res = await http.PostAsync(
                $"{ApiUrl}/clients",
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
            res.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var id = doc.RootElement.GetProperty("id").GetInt32();
            return (id, name);
        }

        public static async Task CleanupClientTreeAsync(
            HttpClient http,
            int clientId,
            IEnumerable<int>? tourIds = null,
            IEnumerable<int>? projectIds = null,
            IEnumerable<int>? hotelIds = null,
            IEnumerable<int>? guideIds = null)
        {
            if (tourIds != null)
            {
                foreach (var tid in tourIds)
                {
                    if (tid > 0) await SafeDeleteAsync(http, $"{ApiUrl}/tours/{tid}");
                }
            }

            var allProjectIds = new HashSet<int>();
            if (projectIds != null)
            {
                foreach (var pid in projectIds)
                {
                    if (pid > 0) allProjectIds.Add(pid);
                }
            }

            if (clientId > 0)
            {
                try
                {
                    var projRes = await http.GetAsync($"{ApiUrl}/projects");
                    if (projRes.IsSuccessStatusCode)
                    {
                        using var doc = JsonDocument.Parse(await projRes.Content.ReadAsStringAsync());
                        if (doc.RootElement.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var p in doc.RootElement.EnumerateArray())
                            {
                                if (p.TryGetProperty("clientId", out var cidEl) &&
                                    cidEl.ValueKind == JsonValueKind.Number &&
                                    cidEl.GetInt32() == clientId &&
                                    p.TryGetProperty("id", out var idEl) &&
                                    idEl.ValueKind == JsonValueKind.Number)
                                {
                                    allProjectIds.Add(idEl.GetInt32());
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Best-effort discovery during cleanup
                }
            }

            foreach (var pid in allProjectIds)
            {
                try
                {
                    var toursRes = await http.GetAsync($"{ApiUrl}/tours?projectId={pid}");
                    if (toursRes.IsSuccessStatusCode)
                    {
                        using var tDoc = JsonDocument.Parse(await toursRes.Content.ReadAsStringAsync());
                        if (tDoc.RootElement.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var t in tDoc.RootElement.EnumerateArray())
                            {
                                if (t.TryGetProperty("id", out var tidEl) && tidEl.ValueKind == JsonValueKind.Number)
                                {
                                    await SafeDeleteAsync(http, $"{ApiUrl}/tours/{tidEl.GetInt32()}");
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Best-effort tour cleanup
                }

                await SafeDeleteAsync(http, $"{ApiUrl}/projects/{pid}");
            }

            if (hotelIds != null)
            {
                foreach (var hid in hotelIds)
                {
                    if (hid > 0) await SafeDeleteAsync(http, $"{ApiUrl}/hotels/{hid}");
                }
            }

            if (guideIds != null)
            {
                foreach (var gid in guideIds)
                {
                    if (gid > 0) await SafeDeleteAsync(http, $"{ApiUrl}/guides/{gid}");
                }
            }

            if (clientId > 0)
            {
                await SafeDeleteAsync(http, $"{ApiUrl}/clients/{clientId}");
            }
        }

        private static async Task SafeDeleteAsync(HttpClient http, string url)
        {
            try
            {
                await http.DeleteAsync(url);
            }
            catch
            {
                // Best-effort cleanup; never throw past teardown
            }
        }
    }
}
