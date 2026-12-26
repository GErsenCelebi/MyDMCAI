using System;
using System.Threading;
using System.Threading.Tasks;
using MyDmc.Api.Controllers;

namespace MyDmc.Api.Services.ItineraryCopilot
{
    public interface IItineraryCopilotAgentService
    {
        Task<AIChatResponse> ExecuteAsync(AIChatRequest request, CancellationToken cancellationToken = default);
    }
}
