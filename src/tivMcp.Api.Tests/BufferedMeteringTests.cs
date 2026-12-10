using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using freebyTech.Common.Metering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// The running server counts tool calls in memory and syncs with the trackItsValue API in the
/// background, so a tool call does not wait on a usage check and a usage report.
/// </summary>
public class BufferedMeteringTests
{
  private const string Allowed = """{"allowed":true,"tier":"free","enforcement":"Enforce","resetAtUtc":"2099-01-01T00:00:00Z","dimensions":[{"name":"calls","used":5,"limit":2000}]}""";
  private const string OneLeft = """{"allowed":true,"tier":"free","enforcement":"Enforce","resetAtUtc":"2099-01-01T00:00:00Z","dimensions":[{"name":"calls","used":1999,"limit":2000}]}""";

  // The server's own sync mode, and a sync interval long enough that only the test triggers one.
  private static readonly IReadOnlyDictionary<string, string?> ServerDefaults = new Dictionary<string, string?>
  {
    [McpTestHost.SyncModeSetting] = null,
    ["USAGEMETERING:COUNTERFLUSHSECONDS"] = "3600",
  };

  private static async Task<JsonElement> ListAccounts(McpTestHost host, string token)
  {
    var body = """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"list_accounts","arguments":{}}}""";
    var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    request.Headers.Accept.ParseAdd("application/json");
    request.Headers.Accept.ParseAdd("text/event-stream");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

    var response = await host.Client.SendAsync(request);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);

    var text = await response.Content.ReadAsStringAsync();
    if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
    {
      text = text.Split('\n').Last(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..];
    }
    return JsonDocument.Parse(text).RootElement.Clone();
  }

  private static bool IsError(JsonElement response) => response.GetProperty("result").TryGetProperty("isError", out var isError) && isError.GetBoolean();

  private static UsageSyncService SyncService(McpTestHost host) => host.Services.GetServices<IHostedService>().OfType<UsageSyncService>().Single();

  private static List<(HttpMethod Method, string Path)> Usage(FakeTivApi api)
  {
    lock (api.UsageRequests)
    {
      return api.UsageRequests.Select(request => (request.Method, request.RequestUri!.AbsolutePath)).ToList();
    }
  }

  [Fact]
  public async Task By_default_the_server_counts_in_the_background_against_the_apis_counts()
  {
    await using var host = await McpTestHost.StartAsync(settings: ServerDefaults);

    var options = host.Services.GetRequiredService<IOptionsMonitor<UsageMeteringOptions>>().CurrentValue;

    Assert.Equal(UsageSyncMode.Background, options.SyncMode);
    Assert.True(options.UsesApiStore);
    Assert.True(options.IsBuffered("mcp-tool"));
  }

  [Fact]
  public async Task The_store_is_the_api_whatever_configuration_says()
  {
    var settings = new Dictionary<string, string?>(ServerDefaults) { ["USAGEMETERING:STORE"] = "Sql" };
    await using var host = await McpTestHost.StartAsync(settings: settings);

    Assert.True(host.Services.GetRequiredService<IOptionsMonitor<UsageMeteringOptions>>().CurrentValue.UsesApiStore);
  }

  [Fact]
  public async Task Tool_calls_after_the_first_make_no_usage_requests_and_a_sync_reports_them_together_as_the_user()
  {
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json(Allowed);
    await using var host = await McpTestHost.StartAsync(api, settings: ServerDefaults);
    var token = McpTestHost.CreateToken();

    for (var i = 0; i < 3; i++)
    {
      Assert.False(IsError(await ListAccounts(host, token)));
    }

    // One check, for the first call; nothing reported yet.
    Assert.Equal([(HttpMethod.Get, "/tiv/usage/check")], Usage(api));
    Assert.Equal(3, api.Requests.Count);

    await SyncService(host).SyncOnceAsync();

    Assert.Equal([(HttpMethod.Get, "/tiv/usage/check"), (HttpMethod.Post, "/tiv/usage/record")], Usage(api));
    Assert.All(api.UsageRequests, request => Assert.Equal(token, request.Headers.Authorization!.Parameter));

    // Nothing new to report, and the user has been idle since: a second sync is silent.
    await SyncService(host).SyncOnceAsync();
    Assert.Equal(2, Usage(api).Count);
  }

  [Fact]
  public async Task A_call_not_yet_reported_counts_toward_the_limit_so_the_next_one_is_refused_without_asking_the_api()
  {
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json(OneLeft);
    await using var host = await McpTestHost.StartAsync(api, settings: ServerDefaults);
    var token = McpTestHost.CreateToken();

    Assert.False(IsError(await ListAccounts(host, token)));
    var refused = await ListAccounts(host, token);

    Assert.True(IsError(refused));
    Assert.StartsWith("This month's assistant tool calls are used up: 2,000 are included in the free plan.", refused.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
    Assert.Single(api.Requests);
    Assert.Single(Usage(api));
  }

  [Fact]
  public async Task Calls_counted_but_not_yet_reported_are_reported_when_the_server_stops()
  {
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json(Allowed);
    var host = await McpTestHost.StartAsync(api, settings: ServerDefaults);
    await ListAccounts(host, McpTestHost.CreateToken());
    Assert.Single(Usage(api));

    await host.DisposeAsync();

    Assert.Equal((HttpMethod.Post, "/tiv/usage/record"), Usage(api).Last());
  }

  [Fact]
  public async Task Each_user_has_their_own_count()
  {
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json(Allowed);
    await using var host = await McpTestHost.StartAsync(api, settings: ServerDefaults);
    var ann = McpTestHost.CreateToken(subject: "auth0|ann");
    var bob = McpTestHost.CreateToken(subject: "auth0|bob");

    await ListAccounts(host, ann);
    await ListAccounts(host, bob);
    await ListAccounts(host, ann);
    await SyncService(host).SyncOnceAsync();

    List<(HttpMethod Method, string? Token)> requests;
    lock (api.UsageRequests)
    {
      requests = api.UsageRequests.Select(request => (request.Method, request.Headers.Authorization!.Parameter)).ToList();
    }
    Assert.Equal(2, requests.Count(request => request.Method == HttpMethod.Get));
    Assert.Single(requests, request => request == (HttpMethod.Post, ann));
    Assert.Single(requests, request => request == (HttpMethod.Post, bob));
  }
}
