using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RestSharp;
using tivMcp.Api.Services;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// Timings are written to the log only for the debug IDs listed in configuration, and each line
/// carries the tool call's reference so one call's lines can be found together.
/// </summary>
public class CallProfilingTests
{
  private const string Budget = """{"id":"b1","description":"Main","year":2026,"month":11,"isNew":false,"categories":[]}""";

  private static IReadOnlyDictionary<string, string?> DebugIds(params string[] ids) =>
    ids.Select((id, index) => new KeyValuePair<string, string?>($"Profiler:DebugLoggingIDList:{index}", id)).ToDictionary(pair => pair.Key, pair => pair.Value);

  private static FakeTivApi Api() =>
    new(request =>
    {
      if (request.Method == HttpMethod.Put)
      {
        return FakeTivApi.Json("{}");
      }
      var path = request.RequestUri!.AbsolutePath;
      if (path.Contains("/budgeting/templates", StringComparison.Ordinal))
      {
        return FakeTivApi.Json("[]");
      }
      return FakeTivApi.Json(path.Contains("/accounting/", StringComparison.Ordinal) ? "{}" : Budget);
    });

  private static FakeTivApi AgentApi() => FakeTivApi.Returning("""{"success":true,"changes":[{"description":"Added 'Aldi'"}],"budget":""" + Budget + "}");

  private static async Task<JsonElement> AddActual(McpTestHost host)
  {
    var body = JsonSerializer.Serialize(
      new
      {
        jsonrpc = "2.0",
        id = 1,
        method = "tools/call",
        @params = new
        {
          name = "add_actual",
          arguments = new
          {
            year = 2026,
            month = 11,
            itemDescription = "Groceries",
            amount = 55.90,
            description = "Aldi",
            date = "2026-11-22",
          },
        },
      }
    );
    var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    request.Headers.Accept.ParseAdd("application/json");
    request.Headers.Accept.ParseAdd("text/event-stream");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", McpTestHost.CreateToken());

    var response = await host.Client.SendAsync(request);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);

    var text = await response.Content.ReadAsStringAsync();
    if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
    {
      text = text.Split('\n').Last(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..];
    }
    var result = JsonDocument.Parse(text).RootElement.Clone();
    Assert.StartsWith("Saved.", result.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
    return result;
  }

  private static List<string> ProfilerLines(RecordingLoggerProvider logs) => logs.Entries.Where(entry => entry.Contains("[Profiler]", StringComparison.Ordinal)).Select(entry => entry.Trim()).ToList();

  [Fact]
  public async Task Nothing_is_timed_in_the_log_unless_a_debug_id_is_listed()
  {
    var logs = new RecordingLoggerProvider();
    await using var host = await McpTestHost.StartAsync(Api(), AgentApi(), logs);

    await AddActual(host);

    Assert.Empty(ProfilerLines(logs));
  }

  [Fact]
  public async Task With_every_debug_id_listed_an_edit_logs_each_request_and_the_whole_call_under_one_reference()
  {
    var logs = new RecordingLoggerProvider();
    await using var host = await McpTestHost.StartAsync(Api(), AgentApi(), logs, DebugIds(CallProfiling.ToolCallDebugId, CallProfiling.BudgetApiDebugId, CallProfiling.AgentApiDebugId));

    await AddActual(host);

    var lines = ProfilerLines(logs);
    var parsed = lines.Select(line => Regex.Match(line, @"^tivMcp\.Api\\(?<id>\w+) -> \[Profiler\] (?<ref>[0-9a-f]{8}) (?<what>.+) took \d+ms$")).ToList();
    Assert.All(parsed, match => Assert.True(match.Success, string.Join('\n', lines)));

    // One reference for the whole tool call.
    Assert.Single(parsed.Select(match => match.Groups["ref"].Value).Distinct());

    var timed = parsed.Select(match => $"{match.Groups["id"].Value}: {match.Groups["what"].Value}").ToList();
    Assert.Equal(
      new[]
      {
        "AgentApi: POST budget-agent/apply-tool",
        "BudgetApi: GET accounting/accounts/all/2026/11",
        "BudgetApi: GET budgeting/budgets/default/2026/11",
        "BudgetApi: GET budgeting/templates",
        "BudgetApi: GET usage/check",
        "BudgetApi: POST usage/record",
        "BudgetApi: PUT budgeting/budgets",
        "ToolCall: tool add_actual",
      },
      timed.Order(StringComparer.Ordinal)
    );

    // The whole-call line comes last: its time covers the allowance check and report too.
    Assert.Equal("ToolCall: tool add_actual", timed[^1]);
    // Reads first, then the agent API, then the save.
    Assert.True(timed.IndexOf("AgentApi: POST budget-agent/apply-tool") < timed.IndexOf("BudgetApi: PUT budgeting/budgets"));
    Assert.True(timed.IndexOf("BudgetApi: GET budgeting/templates") < timed.IndexOf("AgentApi: POST budget-agent/apply-tool"));
  }

  [Fact]
  public async Task Only_the_listed_debug_ids_are_logged_and_they_match_without_regard_to_case()
  {
    var logs = new RecordingLoggerProvider();
    await using var host = await McpTestHost.StartAsync(Api(), AgentApi(), logs, DebugIds("toolcall"));

    await AddActual(host);

    var line = Assert.Single(ProfilerLines(logs));
    Assert.Matches(@"^tivMcp\.Api\\ToolCall -> \[Profiler\] [0-9a-f]{8} tool add_actual took \d+ms$", line);
  }

  [Fact]
  public async Task The_app_name_in_the_line_can_be_set_in_configuration()
  {
    var logs = new RecordingLoggerProvider();
    var settings = new Dictionary<string, string?>(DebugIds(CallProfiling.AgentApiDebugId)) { ["Profiler:AppName"] = "mcp-beta" };
    await using var host = await McpTestHost.StartAsync(Api(), AgentApi(), logs, settings);

    await AddActual(host);

    Assert.StartsWith(@"mcp-beta\AgentApi -> [Profiler] ", Assert.Single(ProfilerLines(logs)));
  }

  [Fact]
  public async Task A_request_that_fails_is_still_timed()
  {
    var logs = new RecordingLoggerProvider();
    var agentApi = FakeTivApi.Returning("""{"detail":"boom"}""", HttpStatusCode.InternalServerError);
    await using var host = await McpTestHost.StartAsync(Api(), agentApi, logs, DebugIds(CallProfiling.AgentApiDebugId, CallProfiling.ToolCallDebugId));

    var body =
      """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"add_actual","arguments":{"year":2026,"month":11,"itemDescription":"Groceries","amount":1,"description":"Aldi","date":"2026-11-22"}}}""";
    var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    request.Headers.Accept.ParseAdd("application/json");
    request.Headers.Accept.ParseAdd("text/event-stream");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", McpTestHost.CreateToken());
    await host.Client.SendAsync(request);

    var lines = ProfilerLines(logs);
    Assert.Contains(lines, line => line.Contains("POST budget-agent/apply-tool took", StringComparison.Ordinal));
    Assert.Contains(lines, line => line.Contains("tool add_actual took", StringComparison.Ordinal));
  }

  [Theory]
  [InlineData(Method.Get, "user/status", "ab12cd34 GET user/status")]
  [InlineData(Method.Put, "budgeting/budgets", "ab12cd34 PUT budgeting/budgets")]
  [InlineData(Method.Post, "budget-agent/apply-tool", "ab12cd34 POST budget-agent/apply-tool")]
  [InlineData(Method.Delete, "budgeting/budgets", "ab12cd34 DELETE budgeting/budgets")]
  public void A_request_label_is_the_reference_the_method_and_the_path(Method method, string path, string expected)
  {
    Assert.Equal(expected, CallProfiling.RequestLabel("ab12cd34", method, path));
  }
}
