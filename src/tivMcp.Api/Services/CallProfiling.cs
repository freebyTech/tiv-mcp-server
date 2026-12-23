using freebyTech.Common.Profiling;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using RestSharp;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Services;

/// <summary>
/// Where a tool call's time goes. Each debug ID is off until it is listed in the Profiler
/// configuration (see the README); when on, one line is logged per timed piece of work, starting
/// with the tool call's reference so the lines of one call can be found together.
/// </summary>
public static class CallProfiling
{
  /// <summary>The whole tool call, including the allowance check and report around it.</summary>
  public const string ToolCallDebugId = "ToolCall";

  /// <summary>Each request to the trackItsValue API.</summary>
  public const string BudgetApiDebugId = "BudgetApi";

  /// <summary>Each request to the trackItsValue agent API.</summary>
  public const string AgentApiDebugId = "AgentApi";

  /// <summary>The debug ID under which each request to the financial news API is timed.</summary>
  public const string FinApiDebugId = "FinApi";

  /// <summary>
  /// The filter to register with the MCP server's call-tool pipeline. Register it before the
  /// other filters so its time covers them.
  /// </summary>
  public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(McpRequestHandler<CallToolRequestParams, CallToolResult> next)
  {
    return async (context, cancellationToken) =>
    {
      var profiler = context.Services?.GetService<IProfilerService>();
      if (profiler == null || !profiler.IsEnabled(ToolCallDebugId))
      {
        return await next(context, cancellationToken);
      }

      var reference = context.Services?.GetService<ICallReference>()?.Value;
      return await profiler.MeasureAsync(ToolCallDebugId, $"{reference} tool {context.Params?.Name}", async () => await next(context, cancellationToken));
    };
  }

  /// <summary>
  /// The label for one request to a service: the tool call's reference, the method and the path.
  /// The query string is left out.
  /// </summary>
  public static string RequestLabel(string reference, Method method, string path)
  {
    return $"{reference} {method.ToString().ToUpperInvariant()} {path}";
  }
}
