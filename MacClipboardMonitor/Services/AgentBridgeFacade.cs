using System.Threading;
using System.Threading.Tasks;

namespace MacClipboardMonitor.Services;

public sealed class AgentBridgeFacade
{
    private readonly CursorAgentBridge _cursor;
    private readonly OpenCodeAgentBridge _openCode;

    public AgentBridgeFacade(AppConfigService config)
    {
        _cursor = new CursorAgentBridge(config);
        _openCode = new OpenCodeAgentBridge(config);
    }

    public Task<AgentBridgeResult> RunAsync(AgentBridgeRequest request, CancellationToken cancellationToken)
    {
        IAgentBridge bridge = request.Provider == AgentProvider.OpenCode
            ? _openCode
            : _cursor;
        return bridge.RunAsync(request, cancellationToken);
    }
}
