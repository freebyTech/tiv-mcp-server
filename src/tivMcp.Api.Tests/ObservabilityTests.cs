using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog.Events;
using Serilog.Parsing;
using System.Net.Http.Headers;
using System.Text;
using tivMcp.Api.Constants;
using tivMcp.Api.Observability;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// Telemetry: when it is on, what a JSON log line looks like, which id goes back to the caller,
/// and what a tool call sends to a collector. See the README, "Observability".
/// </summary>
public class ObservabilityTests
{
  // ---- The switch ----

  [Theory]
  [InlineData(null, null, false)]
  [InlineData("", null, false)]
  [InlineData("   ", null, false)]
  [InlineData("http://otel-collector.observability.svc:4318", null, true)]
  [InlineData("http://otel-collector.observability.svc:4318", "false", true)]
  [InlineData("http://otel-collector.observability.svc:4318", "true", false)]
  [InlineData("http://otel-collector.observability.svc:4318", " TRUE ", false)]
  public void TelemetryIsOn_OnlyWithAnEndpoint_AndNotWhenDisabled(string? endpoint, string? disabled, bool expected)
  {
    Assert.Equal(expected, Telemetry.IsEnabled(endpoint, disabled));
  }

  [Fact]
  public void WithNoEndpoint_NothingIsRegistered()
  {
    WithEnvironment(Telemetry.EndpointVariable, null, () =>
    {
      var services = new ServiceCollection();

      services.AddTelemetry("tiv-mcp-budget");

      Assert.Empty(services);
    });
  }

  [Fact]
  public void WithAnEndpoint_TracingAndMetricsAreRegistered()
  {
    // A port nothing listens on: the exporter retries quietly in the background and is thrown away with the provider.
    WithEnvironment(Telemetry.EndpointVariable, "http://127.0.0.1:1", () =>
    {
      var services = new ServiceCollection();
      services.AddLogging();

      services.AddTelemetry("tiv-mcp-budget");

      using var provider = services.BuildServiceProvider();
      Assert.NotNull(provider.GetService<TracerProvider>());
      Assert.NotNull(provider.GetService<MeterProvider>());
    });
  }

  [Fact]
  public void TheServiceName_IsTheStandardVariable_ElseTheOneGiven()
  {
    Assert.Equal("tiv-mcp-budget", Telemetry.ServiceName(null, "tiv-mcp-budget"));
    Assert.Equal("tiv-mcp-budget", Telemetry.ServiceName("  ", "tiv-mcp-budget"));
    Assert.Equal("beta-mcp", Telemetry.ServiceName(" beta-mcp ", "tiv-mcp-budget"));
  }

  [Theory]
  [InlineData(null, false)]
  [InlineData("", false)]
  [InlineData("deployment.environment.name=beta,service.namespace=tiv", false)]
  [InlineData("deployment.environment.name=beta,service.version=", false)]
  [InlineData("deployment.environment.name=beta, service.version=1.4.2 ,service.namespace=tiv", true)]
  public void TheDeploymentsVersion_IsUsedWhenItIsGiven(string? resourceAttributes, bool given)
  {
    Assert.Equal(given, Telemetry.VersionIsGiven(resourceAttributes));
  }

  [Fact]
  public void TheProtocol_IsHttpProtobuf_UnlessGrpcIsAskedFor()
  {
    Assert.Equal(OtlpExportProtocol.HttpProtobuf, Telemetry.Protocol(null));
    Assert.Equal(OtlpExportProtocol.HttpProtobuf, Telemetry.Protocol("http/protobuf"));
    Assert.Equal(OtlpExportProtocol.Grpc, Telemetry.Protocol("grpc"));
  }

  [Fact]
  public void TheProbe_IsNotTraced_ButOtherRequestsAre()
  {
    Assert.True(Telemetry.IsProbe(new PathString(McpConstants.HealthPath)));
    Assert.False(Telemetry.IsProbe(new PathString(McpConstants.McpPath)));
    Assert.False(Telemetry.IsProbe(PathString.Empty));
  }

  // ---- JSON log lines ----

  private static readonly ActivityTraceId TraceId = ActivityTraceId.CreateFromString("0af7651916cd43dd8448eb211c80319c");
  private static readonly ActivitySpanId SpanId = ActivitySpanId.CreateFromString("b7ad6b7169203331");

  private static JsonElement Line(LogEventLevel level, string template, Exception? exception = null, bool traced = false, params (string Name, object Value)[] properties)
  {
    var all = properties.Select(p => new LogEventProperty(p.Name, new ScalarValue(p.Value))).ToList();
    var logEvent = new LogEvent(new DateTimeOffset(2026, 12, 17, 9, 5, 3, 250, TimeSpan.FromHours(-5)), level, exception, new MessageTemplateParser().Parse(template), all, traced ? TraceId : default, traced ? SpanId : default);
    var output = new StringWriter();

    new JsonLogFormatter().Format(logEvent, output);

    var text = output.ToString();
    // One object, one line.
    Assert.EndsWith(Environment.NewLine, text);
    Assert.DoesNotContain("\n", text.TrimEnd('\r', '\n'));
    return JsonDocument.Parse(text).RootElement;
  }

  [Fact]
  public void AJsonLine_HasTheTimeInUtc_TheLevel_TheMessageAndTheLogger()
  {
    var line = Line(LogEventLevel.Information, "Tool call took {Raised} ms.", properties: new[] { ("Raised", (object)3), ("SourceContext", "tivMcp.Api.Services.TivApiClient") });

    Assert.Equal("2026-12-17T14:05:03.250Z", line.GetProperty("timestamp").GetString());
    Assert.Equal("info", line.GetProperty("level").GetString());
    Assert.Equal("Tool call took 3 ms.", line.GetProperty("message").GetString());
    Assert.Equal("tivMcp.Api.Services.TivApiClient", line.GetProperty("logger").GetString());
    // What the code logged follows as it is; the logger's name is not repeated under Serilog's own key.
    Assert.Equal(3, line.GetProperty("Raised").GetInt32());
    Assert.False(line.TryGetProperty("SourceContext", out _));
  }

  [Fact]
  public void InsideATracedRequest_TheLineCarriesTheTraceAndSpanIds()
  {
    var line = Line(LogEventLevel.Warning, "Slow", traced: true);

    Assert.Equal("0af7651916cd43dd8448eb211c80319c", line.GetProperty("trace_id").GetString());
    Assert.Equal("b7ad6b7169203331", line.GetProperty("span_id").GetString());
  }

  [Fact]
  public void OutsideARequest_TheLineHasNoTraceIds()
  {
    var line = Line(LogEventLevel.Information, "Starting web host");

    Assert.False(line.TryGetProperty("trace_id", out _));
    Assert.False(line.TryGetProperty("span_id", out _));
  }

  [Fact]
  public void AnException_IsWrittenWhole_OnTheSameLine()
  {
    var line = Line(LogEventLevel.Error, "Request {Reference} failed", new InvalidOperationException("first line\nsecond line"), properties: new[] { ("Reference", (object)"1e90036e") });

    Assert.Equal("error", line.GetProperty("level").GetString());
    Assert.Contains("InvalidOperationException", line.GetProperty("exception").GetString());
    Assert.Contains("second line", line.GetProperty("exception").GetString());
    Assert.Equal("1e90036e", line.GetProperty("Reference").GetString());
  }

  [Fact]
  public void ALoggedPropertyNamedLikeOneOfOurs_DoesNotAppearTwice()
  {
    // A duplicate key would make the line invalid for strict readers; JsonDocument would also throw on some.
    var line = Line(LogEventLevel.Information, "Level is {level}", properties: new[] { ("level", (object)"nine"), ("message", "mine") });

    Assert.Equal("info", line.GetProperty("level").GetString());
    Assert.Equal("Level is \"nine\"", line.GetProperty("message").GetString());
    Assert.Single(line.EnumerateObject(), property => property.Name == "level");
    Assert.Single(line.EnumerateObject(), property => property.Name == "message");
  }

  [Theory]
  [InlineData(LogEventLevel.Verbose, "debug")]
  [InlineData(LogEventLevel.Debug, "debug")]
  [InlineData(LogEventLevel.Information, "info")]
  [InlineData(LogEventLevel.Warning, "warning")]
  [InlineData(LogEventLevel.Error, "error")]
  [InlineData(LogEventLevel.Fatal, "critical")]
  public void Levels_UseTheNamesEveryServiceUses(LogEventLevel level, string expected)
  {
    Assert.Equal(expected, JsonLogFormatter.LevelName(level));
  }

  [Theory]
  [InlineData("json", true)]
  [InlineData(" JSON ", true)]
  [InlineData("console", false)]
  [InlineData("", false)]
  [InlineData(null, false)]
  public void JsonIsChosen_OnlyWhenAskedFor(string? format, bool expected)
  {
    Assert.Equal(expected, JsonLogFormatter.IsJson(format));
  }

  // ---- The id that goes back to the caller ----

  [Fact]
  public void ARecordedRequest_GivesItsTraceId()
  {
    using var listener = Listen("test.recorded", ActivitySamplingResult.AllDataAndRecorded);
    using var source = new ActivitySource("test.recorded");
    using var activity = source.StartActivity("request");

    Assert.NotNull(activity);
    Assert.Equal(activity!.TraceId.ToHexString(), TraceIdHeaderMiddleware.RecordedTraceId(activity));
    Assert.Equal(32, TraceIdHeaderMiddleware.RecordedTraceId(activity)!.Length);
  }

  [Fact]
  public void ARequestThatIsNotRecorded_GivesNoId()
  {
    using var listener = Listen("test.unrecorded", ActivitySamplingResult.PropagationData);
    using var source = new ActivitySource("test.unrecorded");
    using var activity = source.StartActivity("request");

    Assert.NotNull(activity);
    Assert.Null(TraceIdHeaderMiddleware.RecordedTraceId(activity));
    Assert.Null(TraceIdHeaderMiddleware.RecordedTraceId(null));
  }

  // ---- End to end: a tool call, a real exporter, a stand-in collector ----

  [Fact]
  public async Task AToolCall_IsExported_WithTheToolsName_AndNothingOfTheUsersData()
  {
    var received = new System.Collections.Concurrent.ConcurrentBag<(string Path, string? ContentType, string Body)>();

    // The stand-in collector: keeps what is posted to it.
    var collectorBuilder = WebApplication.CreateBuilder();
    collectorBuilder.Logging.ClearProviders();
    collectorBuilder.WebHost.UseUrls("http://127.0.0.1:0");
    await using var collector = collectorBuilder.Build();
    collector.MapPost("/{**path}", async (HttpContext context) =>
    {
      using var body = new MemoryStream();
      await context.Request.Body.CopyToAsync(body);
      // Latin-1 keeps every byte, so text inside the protobuf can be searched for.
      received.Add((context.Request.Path.Value!, context.Request.ContentType, Encoding.Latin1.GetString(body.ToArray())));
      return Results.Ok();
    });
    await collector.StartAsync();

    const string subject = "auth0|someone-private";
    var token = McpTestHost.CreateToken(subject: subject);
    string? traceIdHeader = null;
    string? healthHeader = null;
    var protocolIsOurs = Environment.GetEnvironmentVariable(Telemetry.ProtocolVariable) == null;

    await WithEnvironmentAsync(Telemetry.EndpointVariable, collector.Urls.Single(), async () =>
    {
      var api = FakeTivApi.Returning("""{"netWorth":"private-balance-98765"}""");
      await using var host = await McpTestHost.StartAsync(api);

      var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = "get_total_wealth_outlook", arguments = new { range = "1yr" } } });
      var request = new HttpRequestMessage(HttpMethod.Post, McpConstants.McpPath) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
      request.Headers.Accept.ParseAdd("application/json");
      request.Headers.Accept.ParseAdd("text/event-stream");
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
      var answer = await host.Client.SendAsync(request);
      Assert.Equal(System.Net.HttpStatusCode.OK, answer.StatusCode);
      Assert.Contains("private-balance-98765", await answer.Content.ReadAsStringAsync());
      traceIdHeader = answer.Headers.TryGetValues(Telemetry.TraceIdHeader, out var values) ? values.Single() : null;

      var health = await host.Client.GetAsync(McpConstants.HealthPath);
      healthHeader = health.Headers.TryGetValues(Telemetry.TraceIdHeader, out var healthValues) ? healthValues.Single() : null;

      Assert.True(host.Services.GetRequiredService<TracerProvider>().ForceFlush(10_000));
      Assert.True(host.Services.GetRequiredService<MeterProvider>().ForceFlush(10_000));
    });
    await collector.StopAsync();

    // The caller gets the id; a probe is not traced, so it has none to give.
    Assert.NotNull(traceIdHeader);
    Assert.Matches("^[0-9a-f]{32}$", traceIdHeader!);
    Assert.Null(healthHeader);

    if (protocolIsOurs)
    {
      var traces = received.Where(r => r.Path == "/v1/traces").ToList();
      Assert.NotEmpty(traces);
      Assert.All(traces, r => Assert.Equal("application/x-protobuf", r.ContentType));
      var allTraces = string.Concat(traces.Select(r => r.Body));
      Assert.Contains("tiv-mcp-budget", allTraces);
      // The MCP SDK's span says which tool was called.
      Assert.Contains("tools/call", allTraces);
      Assert.Contains("get_total_wealth_outlook", allTraces);

      var metrics = string.Concat(received.Where(r => r.Path == "/v1/metrics").Select(r => r.Body));
      Assert.Contains("http.server.request.duration", metrics);
      Assert.Contains("mcp.server.operation.duration", metrics);

      // Nothing of the person: not who they are, not their token, not what came back.
      foreach (var sent in new[] { allTraces, metrics })
      {
        Assert.DoesNotContain(subject, sent);
        Assert.DoesNotContain("someone-private", sent);
        Assert.DoesNotContain(token, sent);
        Assert.DoesNotContain("private-balance-98765", sent);
      }
    }
  }

  private static async Task WithEnvironmentAsync(string name, string? value, Func<Task> test)
  {
    await EnvironmentGate.WaitAsync();
    var before = Environment.GetEnvironmentVariable(name);
    Environment.SetEnvironmentVariable(name, value);
    try { await test(); }
    finally
    {
      Environment.SetEnvironmentVariable(name, before);
      EnvironmentGate.Release();
    }
  }

  // ---- Helpers ----

  // One at a time: the endpoint variable belongs to the whole process.
  private static readonly SemaphoreSlim EnvironmentGate = new(1, 1);

  private static void WithEnvironment(string name, string? value, Action test)
  {
    EnvironmentGate.Wait();
    var before = Environment.GetEnvironmentVariable(name);
    Environment.SetEnvironmentVariable(name, value);
    try { test(); }
    finally
    {
      Environment.SetEnvironmentVariable(name, before);
      EnvironmentGate.Release();
    }
  }

  private static ActivityListener Listen(string sourceName, ActivitySamplingResult sampling, Action<Activity>? stopped = null)
  {
    var listener = new ActivityListener
    {
      ShouldListenTo = source => source.Name == sourceName,
      Sample = (ref ActivityCreationOptions<ActivityContext> _) => sampling,
      ActivityStopped = activity => stopped?.Invoke(activity),
    };
    ActivitySource.AddActivityListener(listener);
    return listener;
  }
}
