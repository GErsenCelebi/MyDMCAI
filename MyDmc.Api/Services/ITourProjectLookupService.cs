using System.Threading.Tasks;
using MyDmc.Api.Controllers;

namespace MyDmc.Api.Services
{
    public interface ITourProjectLookupService
    {
        Task<AIChatResponse?> TryHandleSpecificEntityQueryAsync(string query, string? contextUrl, string? role);
        Task<AIChatResponse> ExecuteSmartRoomingForTourAsync(int tourId, bool isTurkish = false, string? queryContext = null);
    }
}
