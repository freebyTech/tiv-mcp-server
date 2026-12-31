using freebyTech.Common.ExtensionMethods;
using freebyTech.Common.Interfaces;
using freebyTech.Common.Metering;
using freebyTech.Common.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.AspNetCore.Authentication;
using Serilog;
using tivMcp.Api.Authorization;
using tivMcp.Api.Constants;
using tivMcp.Api.Observability;
using tivMcp.Api.Options;
using tivMcp.Api.Services;
using tivMcp.Api.Services.Interfaces;
using tivMcp.Api.Tools;

namespace tivMcp.Api;

/// <summary>
/// Startup class for tivMcp.Api application.
/// </summary>
public class Startup
{
  readonly string _appName;
  readonly string _fullVersion;
  readonly IExecutionEnvironment _executionEnvironment;

  /// <summary>
  /// Startup class constructor
  /// </summary>
  public Startup(IExecutionEnvironment executionEnvironment, IConfiguration configuration)
  {
    if (executionEnvironment == null || configuration == null)
    {
      throw new Exception("Startup construction not passed correct paramters.");
    }
    _appName = executionEnvironment.GetAppName();
    _fullVersion = executionEnvironment.GetFullVersion();
    _executionEnvironment = executionEnvironment;
  }

  /// <summary>
  /// This method gets called by the runtime. Use this method to add services to the container.
  /// </summary>
  /// <param name="services"></param>
  /// <param name="configuration"></param>
  public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
  {
    if (services == null)
    {
      throw new Exception("Services collection was not passed to ConfigureServices.");
    }

    if (configuration == null)
    {
      throw new Exception("Configuration collection was not passed to ConfigureServices.");
    }

    Log.Information($"Configuring Services for {_appName} {_fullVersion}");

    // Build out the MCPAPP section for configuration. Every value comes from the environment;
    // there are deliberately no defaults, so a missing setting stops the host instead of silently
    // pointing at some other environment.
    var mcpAppSection = configuration.GetSection(McpAppOptions.SectionName);
    services.Configure<McpAppOptions>(mcpAppSection);

    var mcpAppOptions = mcpAppSection.Get<McpAppOptions>() ?? new McpAppOptions();
    var configurationErrors = McpAppOptionsValidator.Validate(mcpAppOptions);
    if (configurationErrors.Count > 0)
    {
      throw new Exception($"Invalid {McpAppOptions.SectionName} configuration: {string.Join(" ", configurationErrors)}");
    }

    // Traces and metrics to an OpenTelemetry Collector; does nothing unless an endpoint is set.
    services.AddTelemetry(Observability.Telemetry.DefaultServiceName);

    Log.Information($"MCP tools will call the trackItsValue API at '{mcpAppOptions.TivApiBaseUrl}'");
    Log.Information($"MCP tools will call the trackItsValue agent API at '{mcpAppOptions.TivAgentApiBaseUrl}'");
    Log.Information($"MCP server will be validating against '{mcpAppOptions.StsAuthority}' for audience '{mcpAppOptions.StsAudience}'");
    if (mcpAppOptions.AdditionalAudiences().Count > 0)
    {
      Log.Information($"MCP server also accepts tokens for: '{string.Join("', '", mcpAppOptions.AdditionalAudiences())}'");
    }

    // The server is an OAuth protected resource. Incoming bearer tokens are validated as JWTs
    // (issuer + signing keys discovered from the authority, audience = this server's own URL).
    // An unauthenticated call is challenged by the MCP handler, whose WWW-Authenticate header
    // points the assistant at the protected resource metadata so it can find the authorization
    // server and sign the user in. The metadata's scopes include offline_access, so the assistant
    // also gets a refresh token; when its access token expires it is challenged again, gets a new
    // one from the authorization server and stays signed in. Sign-in, refresh and client
    // registration all happen at the authorization server: this server never sees a refresh token.
    services
      .AddAuthentication(options =>
      {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = McpAuthenticationDefaults.AuthenticationScheme;
      })
      .AddJwtBearer(options =>
      {
        options.Authority = mcpAppOptions.StsAuthority;
        options.Audience = mcpAppOptions.StsAudience;
        // Off unless configured: tokens issued for another audience (the trackItsValue API's) from
        // a first-party service acting for a signed-in user. The protected resource metadata
        // below still names only this server, so assistants keep asking for its own audience.
        var additionalAudiences = mcpAppOptions.AdditionalAudiences();
        if (additionalAudiences.Count > 0)
        {
          options.TokenValidationParameters.ValidAudiences = additionalAudiences;
        }
      })
      .AddMcp(options =>
      {
        options.ResourceMetadata = new()
        {
          Resource = mcpAppOptions.StsAudience,
          AuthorizationServers = { mcpAppOptions.StsAuthority },
          ScopesSupported = [.. McpScopes.All],
        };
      });

    services.AddAuthorization();

    // The server runs behind a TLS-terminating ingress, so requests reach it as plain http. Honor
    // the ingress's X-Forwarded-Proto so the URLs the server writes about itself (the metadata
    // location in the 401 challenge) say https. Only the scheme is taken from the header, never
    // the host or client address. The proxy's address is not known in advance inside a cluster,
    // so the default loopback-only restriction is lifted; the pod is reachable only through the
    // ingress.
    services.Configure<ForwardedHeadersOptions>(options =>
    {
      options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
      options.KnownIPNetworks.Clear();
      options.KnownProxies.Clear();
    });

    // The one place that decides which token is presented to the trackItsValue API.
    services.AddHttpContextAccessor();
    services.AddScoped<IUserTokenSource, ForwardedUserTokenSource>();

    // One reference per tool call, sent with every request it makes and shown in its errors.
    services.AddScoped<ICallReference, CallReference>();

    // The one client every tool uses to reach the trackItsValue API, as the signed-in user.
    services.AddHttpClient(TivApiClient.HttpClientName);
    services.AddScoped<ITivApiClient, TivApiClient>();
    services.AddHttpClient(TivAgentApiClient.HttpClientName);
    services.AddScoped<ITivAgentApiClient, TivAgentApiClient>();
    services.AddScoped<IBudgetEditor, BudgetEditor>();
    services.AddScoped<IAccountEditor, AccountEditor>();
    services.AddScoped<IToolCallMeter, ToolCallMeter>();

    // The tool call allowance. The trackItsValue API keeps the counts, so the meter's store is
    // always "Api". By default it answers from memory and syncs with the API in the background;
    // USAGEMETERING__SYNCMODE=Foreground makes every tool call ask and report instead.
    services.AddScoped<IUsageCallerAccessor, McpUsageCaller>();
    services.AddScoped<IRemoteUsageClient, TivUsageClient>();
    services.Configure<UsageMeteringOptions>(options => options.SyncMode = UsageSyncMode.Background);
    services.AddUsageMetering(configuration);
    services.PostConfigure<UsageMeteringOptions>(options => options.Store = UsageMeteringOptions.ApiStore);

    // Optional timings, off unless debug IDs are listed in configuration (see the README).
    services.AddProfilerService(configuration.GetSection(ProfilerOptions.SectionName));
    services.PostConfigure<ProfilerOptions>(options =>
    {
      if (string.IsNullOrWhiteSpace(options.AppName))
      {
        options.AppName = _appName;
      }
    });

    services.AddSingleton(new ServerInfo(_appName, _fullVersion));

    var mcpServer = services
      .AddMcpServer(options =>
      {
        // What every assistant is told on connecting: which tools to prefer and how to read a failure.
        options.ServerInstructions = ServerInstructions.Text;
      })
      .WithHttpTransport(options =>
      {
        // Stateless: no server-to-client requests are needed, and it lets the server scale
        // horizontally without session affinity.
        options.SessionMode = HttpServerSessionMode.Stateless;
      })
      // Every tool call is checked against, and counted toward, the user's monthly allowance.
      .WithRequestFilters(filters =>
      {
        // First, so the time it reports covers the allowance check and report as well.
        filters.AddCallToolFilter(CallProfiling.Filter);
        filters.AddCallToolFilter(ToolCallMetering.Filter);
      })
      .WithTools<ServerInfoTools>()
      .WithTools<FinancesTools>()
      .WithTools<BudgetTools>()
      .WithTools<AccountTools>()
      .WithTools<AccountEditTools>()
      .WithTools<AccountManagementTools>()
      .WithTools<UserTools>()
      .WithTools<HoldingTools>()
      .WithTools<HoldingEditTools>()
      .WithTools<HoldingSaleTools>()
      .WithTools<HoldingSplitTools>()
      .WithTools<RecurrenceEditTools>()
      .WithTools<AssetTools>()
      .WithTools<PlanningTools>()
      .WithTools<SummaryTools>()
      .WithTools<BudgetEditTools>()
      .WithTools<BudgetSetupTools>()
      .WithTools<BudgetWizardTools>()
      .WithTools<BudgetLifecycleTools>()
      .WithTools<TrendTools>();

    // The news source tools call the financial news API, so they are only offered where its
    // address is given. That should be only where that API accepts the tokens this server does.
    if (mcpAppOptions.HasFinApi())
    {
      services.AddHttpClient(TivFinApiClient.HttpClientName);
      services.AddScoped<ITivFinApiClient, TivFinApiClient>();
      mcpServer.WithTools<NewsSourceTools>();
    }
  }

  /// <summary>
  /// This method gets called by the runtime. Use this method to configure the HTTP request pipeline.
  /// </summary>
  /// <param name="app"></param>
  public void ConfigureApplication(WebApplication app)
  {
    // First, so everything after it sees the scheme the caller actually used.
    app.UseForwardedHeaders();
    // Early, so the id is on every response, the refused ones included.
    app.UseMiddleware<Observability.TraceIdHeaderMiddleware>();

    if (_executionEnvironment.IsDevelopment() || _executionEnvironment.IsLocal())
    {
      app.UseDeveloperExceptionPage();
    }
    else
    {
      app.UseHsts();
    }

    app.UseRouting();
    app.UseAuthentication();
    app.UseAuthorization();

    // Unauthenticated liveness/readiness probe. Returns nothing about users or configuration.
    app.MapGet(McpConstants.HealthPath, () => Results.Ok(new { status = "ok" }));

    // Glama Connectors' ownership claim. Read by Glama without a token, so no authorization.
    app.MapGet(McpConstants.GlamaClaimPath, () => Results.Content(McpConstants.GlamaClaimJson, "application/json"));

    // Every MCP request must carry a valid token for this server.
    app.MapMcp(McpConstants.McpPath).RequireAuthorization();
  }
}
