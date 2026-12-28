using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Options;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Services;

/// <summary>
/// Puts the tool call allowance in front of every tool: the API is asked before a tool runs, and
/// told after one succeeds. A call that is refused, or that fails, is not counted. Where
/// MCPAPP__METERTOOLCALLS is false (the copy for the in-app advisor) no call is counted.
/// </summary>
public static class ToolCallMetering
{
  // These read nothing of the user's and call no service: one confirms a connection, the other
  // is the fixed list of questions an assistant asks before it creates a budget.
  private static readonly HashSet<string> Unmetered = new(StringComparer.Ordinal) { "get_server_info", "get_budget_wizard_questions" };

  /// <summary>
  /// Whether calls to the named tool count against the allowance.
  /// </summary>
  public static bool IsMetered(string? toolName) => toolName == null || !Unmetered.Contains(toolName);

  /// <summary>
  /// The filter to register with the MCP server's call-tool pipeline.
  /// </summary>
  public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
  {
    return async (context, cancellationToken) =>
    {
      var counted = IsMetered(context.Params?.Name) && context.Services?.GetService<IOptions<McpAppOptions>>()?.Value.MeterToolCalls != false;
      var meter = counted ? context.Services?.GetService<IToolCallMeter>() : null;
      if (meter == null)
      {
        return await next(context, cancellationToken);
      }

      var refusal = await meter.RefusalAsync(cancellationToken);
      if (refusal != null)
      {
        return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = refusal }] };
      }

      var result = await next(context, cancellationToken);
      if (result.IsError != true)
      {
        await meter.RecordAsync(cancellationToken);
      }
      return result;
    };
  }
}
