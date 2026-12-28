using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// The news source tools through the real MCP endpoint: offered only where the financial news
/// API is configured, announced like every other tool, and calling that API as the signed-in user.
/// </summary>
public class NewsSourceToolsEndToEndTests
{
  private const string FinApiBaseUrl = "https://fin.example.test/fin";

  private static readonly string[] NewsSourceTools =
  [
    "add_news_backfill_site",
    "add_news_feed",
    "delete_news_source",
    "get_news_backfill_status",
    "list_news_sources",
    "run_news_backfill",
    "set_news_source_enabled",
    "update_news_backfill_site",
    "update_news_feed",
  ];

  private static readonly Dictionary<string, string?> WithFinApi = new() { ["MCPAPP:TIVFINAPIBASEURL"] = FinApiBaseUrl };

  private static async Task<JsonElement> Rpc(McpTestHost host, string token, string method, object? parameters = null)
  {
    var body = JsonSerializer.Serialize(
      new
      {
        jsonrpc = "2.0",
        id = 1,
        method,
        @params = parameters ?? new { },
      }
    );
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

  private static async Task<Dictionary<string, JsonElement>> ListedTools(McpTestHost host)
  {
    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");
    return response.GetProperty("result").GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!, tool => tool);
  }

  [Fact]
  public async Task The_tools_are_not_offered_where_the_financial_news_api_is_not_configured()
  {
    await using var host = await McpTestHost.StartAsync();

    var tools = await ListedTools(host);

    Assert.DoesNotContain(tools.Keys, name => name.Contains("news", StringComparison.Ordinal));
  }

  [Fact]
  public async Task The_tools_are_offered_where_it_is_and_announced_like_the_others()
  {
    await using var host = await McpTestHost.StartAsync(settings: WithFinApi);

    var tools = await ListedTools(host);

    Assert.Equal(NewsSourceTools, tools.Keys.Where(name => name.Contains("news", StringComparison.Ordinal)).Order());
    foreach (var name in NewsSourceTools)
    {
      var tool = tools[name];
      var annotations = tool.GetProperty("annotations");
      Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("title").GetString()));
      Assert.Equal(tool.GetProperty("title").GetString(), annotations.GetProperty("title").GetString());
      Assert.Equal(name is "list_news_sources" or "get_news_backfill_status", annotations.GetProperty("readOnlyHint").GetBoolean());
      // Destructive: what replaces or removes something that was there. Adding a source and asking for a backfill do not.
      Assert.Equal(name is "set_news_source_enabled" or "delete_news_source" or "update_news_feed" or "update_news_backfill_site", annotations.GetProperty("destructiveHint").GetBoolean());
      Assert.StartsWith("For trackItsValue administrators only", tool.GetProperty("description").GetString());
    }
    var titles = tools.Values.Select(tool => tool.GetProperty("title").GetString()).ToList();
    Assert.Equal(titles.Count, titles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
  }

  [Fact]
  public async Task Listing_calls_the_financial_news_api_with_the_token_the_assistant_presented()
  {
    const string sources = """{"feeds":[{"id":"fed_press"}],"backfill_sites":[]}""";
    var finApi = FakeTivApi.Returning(sources);
    await using var host = await McpTestHost.StartAsync(tivApi: FakeTivApi.Returning("{}"), settings: WithFinApi, tivFinApi: finApi);
    var token = McpTestHost.CreateToken();

    var response = await Rpc(host, token, "tools/call", new { name = "list_news_sources", arguments = new { search = "fed" } });

    Assert.Equal(sources, response.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
    Assert.Equal($"{FinApiBaseUrl}/sources?q=fed", finApi.SingleRequest.RequestUri!.AbsoluteUri);
    Assert.Equal(token, finApi.SingleRequest.Headers.Authorization!.Parameter);
  }

  [Fact]
  public async Task Someone_who_is_not_an_administrator_gets_the_apis_refusal_as_a_tool_error()
  {
    var finApi = FakeTivApi.Returning("""{"detail":"This is open to administrators only."}""", HttpStatusCode.Forbidden);
    await using var host = await McpTestHost.StartAsync(tivApi: FakeTivApi.Returning("{}"), settings: WithFinApi, tivFinApi: finApi);

    var response = await Rpc(
      host,
      McpTestHost.CreateToken(),
      "tools/call",
      new
      {
        name = "add_news_feed",
        arguments = new
        {
          id = "ecb_press",
          name = "ECB press",
          url = "https://www.ecb.europa.eu/rss/press.html",
          mode = "fetch_page",
        },
      }
    );

    var result = response.GetProperty("result");
    Assert.True(result.GetProperty("isError").GetBoolean());
    Assert.EndsWith(
      "Adding the source failed. trackItsValue refused this request: This is open to administrators only. Nothing was added.",
      result.GetProperty("content")[0].GetProperty("text").GetString()
    );
  }
}
