using System.Threading;
using System.Threading.Tasks;

namespace MacClipboardMonitor.Services;

public interface IAgentBridge
{
    AgentProvider Provider { get; }
    Task<AgentBridgeResult> RunAsync(AgentBridgeRequest request, CancellationToken cancellationToken);
}
