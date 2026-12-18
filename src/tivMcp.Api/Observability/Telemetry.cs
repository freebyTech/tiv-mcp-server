#nullable enable
using System;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using tivMcp.Api.Constants;

namespace tivMcp.Api.Observability
{
  /// <summary>
  /// Traces and metrics, sent by OTLP to the OpenTelemetry Collector. Off unless an endpoint is
  /// configured, so the server runs as before on a laptop and in a cluster that has no collector.
  /// The settings are the standard OTEL_* environment variables; see the README, "Observability".
  /// </summary>
  public static class Telemetry
  {
    /// <summary>The standard variable naming where telemetry is sent. Unset or empty: telemetry is off.</summary>
    public const string EndpointVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The standard variable that switches the SDK off whatever else is set.</summary>
    public const string DisabledVariable = "OTEL_SDK_DISABLED";

    public const string ProtocolVariable = "OTEL_EXPORTER_OTLP_PROTOCOL";
    public const string ServiceNameVariable = "OTEL_SERVICE_NAME";
    public const string ResourceAttributesVariable = "OTEL_RESOURCE_ATTRIBUTES";

    /// <summary>Whether the standard resource attributes variable already names a service.version.</summary>
    public static bool VersionIsGiven(string? resourceAttributes) =>
      (resourceAttributes ?? string.Empty).Split(',').Any(pair => pair.Trim().StartsWith("service.version=", StringComparison.Ordinal) && pair.Trim().Length > "service.version=".Length);

    /// <summary>The name the server reports under when OTEL_SERVICE_NAME is not set.</summary>
    public const string DefaultServiceName = "tiv-mcp-budget";

    /// <summary>
    /// The name the MCP SDK reports under: a span for each MCP request (the method and, for a tool
    /// call, the tool's name) and how long sessions and requests take. It records no arguments
    /// and no results.
    /// </summary>
    public const string McpSdkTelemetryName = "Experimental.ModelContextProtocol";

    /// <summary>The response header that carries a traced request's id back to its caller.</summary>
    public const string TraceIdHeader = "X-Trace-Id";

    /// <summary>Whether telemetry is on for these two settings.</summary>
    public static bool IsEnabled(string? endpoint, string? disabled) =>
      !string.IsNullOrWhiteSpace(endpoint) && !string.Equals(disabled?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether telemetry is on in this process.</summary>
    public static bool IsEnabled() =>
      IsEnabled(Environment.GetEnvironmentVariable(EndpointVariable), Environment.GetEnvironmentVariable(DisabledVariable));

    /// <summary>
    /// A request that is only a liveness or readiness probe. Probes arrive every few seconds and
    /// would bury the real requests, so they are not traced.
    /// </summary>
    public static bool IsProbe(PathString path) =>
      path.HasValue && string.Equals(path.Value, McpConstants.HealthPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>The name this service is known by: the standard variable when set, else the one given.</summary>
    public static string ServiceName(string? fromEnvironment, string fallback) =>
      string.IsNullOrWhiteSpace(fromEnvironment) ? fallback : fromEnvironment.Trim();

    /// <summary>
    /// The exporter's protocol: http/protobuf unless the standard variable asks for gRPC. The SDK's
    /// own default is gRPC, which the collector's port 4318 does not speak.
    /// </summary>
    public static OtlpExportProtocol Protocol(string? fromEnvironment) =>
      string.Equals(fromEnvironment?.Trim(), "grpc", StringComparison.OrdinalIgnoreCase) ? OtlpExportProtocol.Grpc : OtlpExportProtocol.HttpProtobuf;

    /// <summary>
    /// Registers tracing and metrics when telemetry is on; does nothing when it is off. The
    /// endpoint, sampling and resource attributes are the SDK's standard OTEL_* variables.
    /// </summary>
    public static IServiceCollection AddTelemetry(this IServiceCollection services, string defaultServiceName)
    {
      if (!IsEnabled()) return services;

      var serviceName = ServiceName(Environment.GetEnvironmentVariable(ServiceNameVariable), defaultServiceName);
      // The version a deployment names (the chart passes the image's tag in OTEL_RESOURCE_ATTRIBUTES)
      // says more than the assembly's, so the assembly's is only used when none is given.
      var version = VersionIsGiven(Environment.GetEnvironmentVariable(ResourceAttributesVariable))
        ? null
        : Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
      var protocol = Protocol(Environment.GetEnvironmentVariable(ProtocolVariable));

      services.AddOpenTelemetry()
        .ConfigureResource(resource => resource.AddService(serviceName, serviceVersion: version))
        .WithTracing(tracing => tracing
          .AddAspNetCoreInstrumentation(options => options.Filter = context => !IsProbe(context.Request.Path))
          .AddHttpClientInstrumentation()
          .AddSource(McpSdkTelemetryName)
          .AddOtlpExporter(options => options.Protocol = protocol))
        .WithMetrics(metrics => metrics
          .AddAspNetCoreInstrumentation()
          .AddHttpClientInstrumentation()
          .AddRuntimeInstrumentation()
          .AddMeter(McpSdkTelemetryName)
          .AddOtlpExporter(options => options.Protocol = protocol));

      return services;
    }
  }
}
