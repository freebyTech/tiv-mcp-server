#nullable enable
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace tivMcp.Api.Observability
{
  /// <summary>
  /// Sends a traced request's id back in the <c>X-Trace-Id</c> response header, so a person who
  /// sees an error can quote the id that finds the request, in every service, in Grafana. A request
  /// that is not being recorded gets no header: its id would find nothing.
  /// </summary>
  public class TraceIdHeaderMiddleware
  {
    private readonly RequestDelegate _next;

    public TraceIdHeaderMiddleware(RequestDelegate next)
    {
      _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
      var traceId = RecordedTraceId(Activity.Current);
      if (traceId != null)
      {
        context.Response.OnStarting(() =>
        {
          context.Response.Headers[Telemetry.TraceIdHeader] = traceId;
          return Task.CompletedTask;
        });
      }
      return _next(context);
    }

    /// <summary>The id of the trace an activity belongs to when that trace is being recorded, else null.</summary>
    public static string? RecordedTraceId(Activity? activity) =>
      activity != null && activity.Recorded && activity.IdFormat == ActivityIdFormat.W3C ? activity.TraceId.ToHexString() : null;
  }
}
