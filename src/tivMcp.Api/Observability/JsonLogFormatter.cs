#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Json;

namespace tivMcp.Api.Observability
{
  /// <summary>
  /// Writes each log event as one JSON object on one line, in the shape the cluster's log
  /// collector reads: <c>timestamp</c>, <c>level</c>, <c>message</c>, <c>logger</c>, and
  /// <c>trace_id</c> / <c>span_id</c> when the line was written inside a request. The ids are
  /// what let Grafana go from a trace to its log lines and back. Chosen with LOG_FORMAT=json.
  /// </summary>
  public class JsonLogFormatter : ITextFormatter
  {
    /// <summary>The setting that picks the output: <c>json</c> for this formatter, anything else for the console.</summary>
    public const string FormatVariable = "LOG_FORMAT";

    // Names this formatter writes itself; a logged property of the same name is skipped so a
    // line never carries one key twice.
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal) { "timestamp", "level", "message", "logger", "trace_id", "span_id", "exception", "SourceContext" };

    private static readonly JsonValueFormatter ValueFormatter = new(typeTagName: null);

    public static bool IsJson(string? format) => string.Equals(format?.Trim(), "json", StringComparison.OrdinalIgnoreCase);

    /// <summary>The level names every tiv service uses, whatever its logging library calls them.</summary>
    public static string LevelName(LogEventLevel level) => level switch
    {
      LogEventLevel.Verbose => "debug",
      LogEventLevel.Debug => "debug",
      LogEventLevel.Information => "info",
      LogEventLevel.Warning => "warning",
      LogEventLevel.Error => "error",
      LogEventLevel.Fatal => "critical",
      _ => "info",
    };

    public void Format(LogEvent logEvent, TextWriter output)
    {
      output.Write("{\"timestamp\":\"");
      output.Write(logEvent.Timestamp.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
      output.Write("\",\"level\":\"");
      output.Write(LevelName(logEvent.Level));
      output.Write("\",\"message\":");
      JsonValueFormatter.WriteQuotedJsonString(logEvent.RenderMessage(), output);

      if (logEvent.Properties.TryGetValue("SourceContext", out var source) && source is ScalarValue { Value: string logger })
      {
        output.Write(",\"logger\":");
        JsonValueFormatter.WriteQuotedJsonString(logger, output);
      }

      if (logEvent.TraceId is { } traceId && logEvent.SpanId is { } spanId)
      {
        output.Write(",\"trace_id\":\"");
        output.Write(traceId.ToHexString());
        output.Write("\",\"span_id\":\"");
        output.Write(spanId.ToHexString());
        output.Write('"');
      }

      if (logEvent.Exception != null)
      {
        output.Write(",\"exception\":");
        JsonValueFormatter.WriteQuotedJsonString(logEvent.Exception.ToString(), output);
      }

      foreach (var property in logEvent.Properties)
      {
        if (Reserved.Contains(property.Key)) continue;
        output.Write(',');
        JsonValueFormatter.WriteQuotedJsonString(property.Key, output);
        output.Write(':');
        ValueFormatter.Format(property.Value, output);
      }

      output.Write('}');
      output.WriteLine();
    }
  }
}
