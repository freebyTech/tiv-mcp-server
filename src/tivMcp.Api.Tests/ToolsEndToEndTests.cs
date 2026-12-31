using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Server;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// Tool calls through the whole server, as an assistant makes them: a JSON-RPC request with the
/// user's token comes in on /mcp, and a request to the trackItsValue API goes out. Only the API
/// itself is a stand-in.
/// </summary>
public class ToolsEndToEndTests
{
  private static readonly string[] ReadOnlyTools =
  [
    "get_account_activity_months",
    "get_account_holdings",
    "get_account_holdings_journal",
    "get_account_monthly_deposits",
    "get_account_recurrences",
    "get_accounts_overview",
    "get_accounts_summary",
    "get_asset_price_history",
    "get_available_accounts",
    "get_budget",
    "get_budget_summary",
    "get_budget_wizard_questions",
    "get_category_trends",
    "get_debt_payoff_plan",
    "get_holding",
    "get_holding_journal",
    "get_holding_sale_lines",
    "get_holdings_for_month",
    "get_holdings_overview",
    "get_holdings_tax_summary",
    "get_item_trends",
    "get_months_status",
    "get_recurrence",
    "get_recurrence_expected_amount",
    "get_server_info",
    "get_total_wealth_outlook",
    "get_user_status",
    "list_finances",
    "preview_holding_sale",
    "list_account_options",
    "list_accounts",
    "list_asset_classes",
    "list_budgets",
    "list_holding_sale_categories",
    "list_holding_sales",
    "list_holding_split_decisions",
    "list_holding_split_questions",
    "list_holding_transfer_targets",
    "list_holdings_tax_years",
    "list_notifications",
    "list_open_lots",
    "list_recurrences",
    "list_trend_groupings",
    "list_trend_items",
    "list_watched_holdings",
    "search_assets",
  ];

  // Tools that change the user's accounts the way the website's account page does.
  private static readonly string[] AccountManagementTools =
  [
    "add_account_category",
    "add_account_transaction",
    "close_account_month",
    "combine_account_transactions",
    "create_account",
    "delete_account_transaction",
    "remove_account",
    "rename_account",
    "rename_account_category",
    "reopen_account_month",
    "separate_account_transactions",
    "set_account_balance",
    "set_account_transaction_verified",
    "set_up_account_interest",
    "transfer_between_accounts",
    "update_account_transaction",
  ];

  // Tools that change the user's holdings. Each is one request to the API, which saves it or refuses it.
  private static readonly string[] HoldingEditTools = ["add_holding", "answer_holding_split_questions", "lookup_asset", "remove_holding", "reverse_holding_sale", "sell_holding", "swap_holdings", "transfer_holding", "update_holding"];

  // Tools that change the user's recurring items. Each is one request to the API, which saves it or refuses it.
  private static readonly string[] RecurrenceEditTools = ["delete_recurrence", "run_recurrence_now", "update_recurrence"];

  // Tools that change the user's data. Assistants are told so, and may ask the user first.
  private static readonly string[] WriteTools =
  [
    "use_finances",
    "add_actual",
    "add_actuals",
    "add_category",
    "add_item",
    "combine_actuals",
    "create_budget",
    "create_budget_from_answers",
    "close_budget",
    "delete_actual",
    "delete_budget",
    "delete_category",
    "delete_item",
    "move_actual",
    "move_budget",
    "rectify_budget",
    "rectify_category",
    "rectify_item",
    "reopen_budget",
    "reorder_category",
    "reorder_item",
    "separate_actuals",
    "set_actual_account",
    "set_budget_prediction",
    "set_item_account",
    "split_actual",
    "update_actual",
    "update_category",
    "update_estimates",
    "update_item",
    "verify_account_transactions",
    .. AccountManagementTools,
    .. HoldingEditTools,
    .. RecurrenceEditTools,
  ];

  // Write tools that only ever add something; every other write tool replaces or removes data.
  private static readonly string[] AdditiveTools =
  [
    "use_finances",
    "add_account_category",
    "add_account_transaction",
    "add_actual",
    "add_actuals",
    "add_category",
    "add_item",
    "add_holding",
    "create_account",
    "create_budget",
    "create_budget_from_answers",
    "lookup_asset",
    "run_recurrence_now",
    "set_up_account_interest",
    "transfer_between_accounts",
  ];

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

    // The server may answer as plain JSON or as a one-message event stream.
    var text = await response.Content.ReadAsStringAsync();
    if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
    {
      text = text.Split('\n').Last(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..];
    }
    return JsonDocument.Parse(text).RootElement.Clone();
  }

  private static Task<JsonElement> CallTool(McpTestHost host, string token, string name, object arguments) => Rpc(host, token, "tools/call", new { name, arguments });

  private static string ResultText(JsonElement response) => response.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;

  private static bool IsError(JsonElement response) => response.GetProperty("result").TryGetProperty("isError", out var isError) && isError.GetBoolean();

  [Fact]
  public async Task The_server_offers_exactly_the_documented_tools()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");

    var names = response.GetProperty("result").GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()).Order();
    Assert.Equal(ReadOnlyTools.Concat(WriteTools).Order(), names);
  }

  [Fact]
  public async Task Each_tool_is_announced_to_assistants_as_reading_or_changing_data()
  {
    // Assistants use these hints to decide whether to ask the user first, so a tool that changes
    // data must never be announced as read-only, and one that removes or replaces data must say so.
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");

    foreach (var tool in response.GetProperty("result").GetProperty("tools").EnumerateArray())
    {
      var name = tool.GetProperty("name").GetString()!;
      var annotations = tool.GetProperty("annotations");
      var isWrite = WriteTools.Contains(name);

      Assert.Equal(!isWrite, annotations.GetProperty("readOnlyHint").GetBoolean());
      Assert.Equal(isWrite && !AdditiveTools.Contains(name), annotations.GetProperty("destructiveHint").GetBoolean());
      Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString()));
    }
  }

  [Fact]
  public async Task Each_tool_is_announced_with_its_own_title()
  {
    // Registries and assistants show the title to people in place of the tool's name, and
    // refuse a server that leaves one out. Both places a client may read it from must hold it.
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");

    var titles = new List<string>();
    foreach (var tool in response.GetProperty("result").GetProperty("tools").EnumerateArray())
    {
      var title = tool.GetProperty("title").GetString();
      Assert.False(string.IsNullOrWhiteSpace(title), $"{tool.GetProperty("name").GetString()} has no title");
      Assert.Equal(title, tool.GetProperty("annotations").GetProperty("title").GetString());
      Assert.NotEqual(tool.GetProperty("name").GetString(), title);
      titles.Add(title!);
    }
    Assert.Equal(titles.Count, titles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
  }

  [Theory]
  [InlineData("add_actual")]
  [InlineData("add_actuals")]
  public async Task Tools_that_record_transactions_tell_assistants_to_leave_the_default_accounts_ids_out(string toolName)
  {
    // An account id on a new transaction is a link, which the API posts as the far side of a
    // transfer. An assistant that passes the default account's ids to be safe would be asking
    // for a transfer from an account to itself, so the tools must say to leave them out.
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");

    var tool = response.GetProperty("result").GetProperty("tools").EnumerateArray().Single(tool => tool.GetProperty("name").GetString() == toolName);
    var description = tool.GetProperty("description").GetString();
    Assert.Contains("Leave accountLinkId and accountCategoryLinkId empty when the transaction uses the item's default account", description);
    Assert.Contains("Only pass account ids to use a different account than the default.", description);
    Assert.Contains("never pass that account's ids either", description);
    // The same guidance sits on the argument itself, where an assistant filling it in reads it.
    Assert.Contains("id of a different account than the default", tool.GetProperty("inputSchema").GetRawText());
  }

  [Fact]
  public void Every_tool_method_is_listed_here_as_reading_or_changing_data()
  {
    var toolNames = typeof(Startup)
      .Assembly.GetTypes()
      .Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() != null)
      // The news source tools are only offered where the financial news API is configured, which
      // this host is not; NewsSourceToolsEndToEndTests checks how they are announced.
      .Where(type => type != typeof(Tools.NewsSourceTools))
      .SelectMany(type => type.GetMethods())
      .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
      .Where(attribute => attribute != null)
      .Select(attribute => attribute!.Name)
      .Order();

    Assert.Equal(ReadOnlyTools.Concat(WriteTools).Order(), toolNames);
  }

  [Fact]
  public async Task A_write_tool_gets_the_data_has_the_agent_api_edit_it_and_saves_it_as_the_same_user()
  {
    const string budget = """{"id":"b-1","isNew":false,"budgetCategories":[]}""";
    const string edited = """{"id":"b-1","isDirty":true,"budgetCategories":[{"isNew":true}]}""";
    string? saved = null;
    var api = new FakeTivApi(request =>
    {
      if (request.Method == HttpMethod.Put)
      {
        saved = request.Content!.ReadAsStringAsync().Result;
        return FakeTivApi.Json(edited);
      }
      return FakeTivApi.Json(request.RequestUri!.AbsolutePath.EndsWith("/budgeting/templates") ? "[]" : budget);
    });
    string? sentToAgent = null;
    var agentApi = new FakeTivApi(request =>
    {
      sentToAgent = request.Content!.ReadAsStringAsync().Result;
      return FakeTivApi.Json("""{"success":true,"changes":[{"description":"Added 'Aldi' ($55.90) to 'Groceries'"}],"budget":""" + edited + "}");
    });
    await using var host = await McpTestHost.StartAsync(api, agentApi);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(
      host,
      token,
      "add_actual",
      new
      {
        year = 2026,
        month = 11,
        itemDescription = "Groceries",
        amount = 55.90,
        description = "Aldi",
        date = "2026-11-22",
      }
    );

    Assert.False(IsError(response));
    Assert.Equal("Saved. Added 'Aldi' ($55.90) to 'Groceries'", ResultText(response));

    Assert.Equal($"{McpTestHost.TivAgentApiBaseUrl}/budget-agent/apply-tool", agentApi.SingleRequest.RequestUri!.AbsoluteUri);
    var agentRequest = JsonDocument.Parse(sentToAgent!).RootElement;
    Assert.Equal("add_actual", agentRequest.GetProperty("tool").GetString());
    Assert.Equal("Groceries", agentRequest.GetProperty("arguments").GetProperty("item_description").GetString());
    Assert.Equal(55.90m, agentRequest.GetProperty("arguments").GetProperty("amount").GetDecimal());

    var put = Assert.Single(api.Requests, request => request.Method == HttpMethod.Put);
    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/budgeting/budgets", put.RequestUri!.AbsoluteUri);
    Assert.Equal(edited, saved);
    Assert.All(api.Requests.Append(agentApi.SingleRequest), request => Assert.Equal(token, request.Headers.Authorization!.Parameter));
  }

  [Fact]
  public async Task When_the_api_refuses_the_save_the_user_is_told_why()
  {
    var api = new FakeTivApi(request =>
      request.Method == HttpMethod.Put
        ? FakeTivApi.Json("\"This budget is closed and cannot be changed.\"", HttpStatusCode.Conflict)
        : FakeTivApi.Json(request.RequestUri!.AbsolutePath.EndsWith("/budgeting/templates") ? "[]" : """{"id":"b-1","isNew":false}""")
    );
    var agentApi = FakeTivApi.Returning("""{"success":true,"changes":[],"budget":{"id":"b-1"}}""");
    await using var host = await McpTestHost.StartAsync(api, agentApi);

    var response = await CallTool(host, McpTestHost.CreateToken(), "rectify_budget", new { year = 2026, month = 11 });

    Assert.True(IsError(response));
    Assert.Contains("This budget is closed and cannot be changed.", ResultText(response));
  }

  [Fact]
  public async Task A_tool_call_reaches_the_api_as_the_signed_in_user_and_returns_its_answer()
  {
    const string budgets = """[{"description":"default","year":2026,"month":11}]""";
    var api = FakeTivApi.Returning(budgets);
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(host, token, "list_budgets", new { count = 3 });

    Assert.False(IsError(response));
    Assert.Equal(budgets, ResultText(response));
    Assert.Equal(HttpMethod.Get, api.SingleRequest.Method);
    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/budgeting/budgets/list/3", api.SingleRequest.RequestUri!.AbsoluteUri);
    // The API must see the very token the assistant presented, so it resolves the same user.
    Assert.Equal(token, api.SingleRequest.Headers.Authorization!.Parameter);
  }

  [Fact]
  public async Task Arguments_arrive_by_name_and_optional_ones_may_be_left_out()
  {
    var api = FakeTivApi.Returning("{}");
    await using var host = await McpTestHost.StartAsync(api);

    await CallTool(host, McpTestHost.CreateToken(), "get_budget", new { year = 2026, month = 7 });
    await CallTool(host, McpTestHost.CreateToken(), "get_total_wealth_outlook", new { range = "1yr" });

    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/budgeting/budgets/default/2026/7", api.Requests[0].RequestUri!.AbsoluteUri);
    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/dashboards/total-wealth?range=1yr", api.Requests[1].RequestUri!.AbsoluteUri);
  }

  [Fact]
  public async Task A_summary_tool_passes_the_apis_json_to_the_agent_api_as_the_same_user()
  {
    const string budget = """{"description":"default","year":2026,"month":11,"budgetCategories":[]}""";
    var api = FakeTivApi.Returning(budget);
    string? sentToAgent = null;
    var agentApi = new FakeTivApi(request =>
    {
      sentToAgent = request.Content!.ReadAsStringAsync().Result;
      return FakeTivApi.Json("""{"summary":["Budget: default 2026-11","Income: Estimated=$0.00, Actual=$0.00"]}""");
    });
    await using var host = await McpTestHost.StartAsync(api, agentApi);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(host, token, "get_budget_summary", new { year = 2026, month = 11 });

    Assert.False(IsError(response));
    Assert.Equal("Budget: default 2026-11\nIncome: Estimated=$0.00, Actual=$0.00", ResultText(response));
    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/budgeting/budgets/default/2026/11", api.SingleRequest.RequestUri!.AbsoluteUri);
    Assert.Equal(HttpMethod.Post, agentApi.SingleRequest.Method);
    Assert.Equal($"{McpTestHost.TivAgentApiBaseUrl}/budget-agent/summarize-budget", agentApi.SingleRequest.RequestUri!.AbsoluteUri);
    Assert.Equal($$"""{"budget":{{budget}}}""", sentToAgent);
    Assert.Equal(token, agentApi.SingleRequest.Headers.Authorization!.Parameter);
  }

  [Fact]
  public async Task A_refusal_from_the_agent_api_comes_back_as_a_tool_error_and_does_not_hide_the_reason()
  {
    var api = FakeTivApi.Returning("{}");
    var agentApi = FakeTivApi.Returning("""{"detail":"Invalid audience"}""", HttpStatusCode.Forbidden);
    await using var host = await McpTestHost.StartAsync(api, agentApi);

    var response = await CallTool(host, McpTestHost.CreateToken(), "get_accounts_summary", new { year = 2026, month = 11 });

    Assert.True(IsError(response));
    Assert.Contains("trackItsValue refused this request: Invalid audience", ResultText(response));
  }

  [Fact]
  public async Task A_refusal_from_the_api_comes_back_as_a_tool_error_the_user_can_read()
  {
    var api = FakeTivApi.Returning("""{"StatusCode":403,"Message":"This action requires user level 3 (you're at 1)."}""", HttpStatusCode.Forbidden);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "get_total_wealth_outlook", new { });

    Assert.True(IsError(response));
    Assert.Contains("trackItsValue refused this request: This action requires user level 3 (you're at 1).", ResultText(response));
  }

  [Fact]
  public async Task A_bad_argument_comes_back_as_a_tool_error_and_nothing_is_sent_to_the_api()
  {
    var api = FakeTivApi.Returning("{}");
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "get_budget", new { year = 2026, month = 13 });

    Assert.True(IsError(response));
    Assert.Contains("month must be between 1 (January) and 12 (December)", ResultText(response));
    Assert.Empty(api.Requests);
  }

  [Fact]
  public async Task A_server_fault_in_the_api_does_not_leak_its_detail_to_the_assistant()
  {
    var api = FakeTivApi.Returning("""{"StatusCode":500,"Message":"SqlException: Login failed for user 'sa'."}""", HttpStatusCode.InternalServerError);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "list_accounts", new { });

    Assert.True(IsError(response));
    Assert.DoesNotContain("SqlException", response.GetRawText());
  }

  [Fact]
  public async Task A_list_of_transactions_arrives_as_objects_and_is_applied_and_saved_once()
  {
    const string edited = """{"id":"b-1","isDirty":true}""";
    var api = new FakeTivApi(request =>
      request.Method == HttpMethod.Put ? FakeTivApi.Json(edited) : FakeTivApi.Json(request.RequestUri!.AbsolutePath.EndsWith("/budgeting/templates") ? "[]" : """{"id":"b-1","isNew":false}""")
    );
    string? sentToAgent = null;
    var agentApi = new FakeTivApi(request =>
    {
      sentToAgent = request.Content!.ReadAsStringAsync().Result;
      return FakeTivApi.Json("{\"success\":true,\"changes\":[{\"description\":\"Added two\"}],\"budget\":" + edited + "}");
    });
    await using var host = await McpTestHost.StartAsync(api, agentApi);

    var response = await CallTool(
      host,
      McpTestHost.CreateToken(),
      "add_actuals",
      new
      {
        year = 2026,
        month = 11,
        actuals = new object[]
        {
          new
          {
            itemDescription = "Groceries",
            amount = 55.90,
            description = "Aldi",
            date = "2026-11-22",
          },
          new
          {
            itemDescription = "Restaurants",
            amount = 59,
            description = "Parks Pizza",
            date = "2026-11-22",
            isCreditWithdrawl = true,
          },
        },
      }
    );

    Assert.False(IsError(response));
    Assert.Equal("Saved. Added two", ResultText(response));
    Assert.Equal($"{McpTestHost.TivAgentApiBaseUrl}/budget-agent/apply-tools", agentApi.SingleRequest.RequestUri!.AbsoluteUri);
    var calls = JsonDocument.Parse(sentToAgent!).RootElement.GetProperty("calls");
    Assert.Equal(2, calls.GetArrayLength());
    Assert.Equal("Aldi", calls[0].GetProperty("arguments").GetProperty("description").GetString());
    Assert.False(calls[0].GetProperty("arguments").GetProperty("is_credit_withdrawl").GetBoolean());
    Assert.True(calls[1].GetProperty("arguments").GetProperty("is_credit_withdrawl").GetBoolean());
    Assert.Single(api.Requests, request => request.Method == HttpMethod.Put);
  }

  private static async Task<(JsonElement Response, JsonElement SentToAgent)> CallEditTool(string name, object arguments)
  {
    const string edited = """{"id":"b-1","isDirty":true}""";
    var api = new FakeTivApi(request =>
      request.Method == HttpMethod.Put ? FakeTivApi.Json(edited) : FakeTivApi.Json(request.RequestUri!.AbsolutePath.EndsWith("/budgeting/templates") ? "[]" : """{"id":"b-1","isNew":false}""")
    );
    string? sentToAgent = null;
    var agentApi = new FakeTivApi(request =>
    {
      sentToAgent = request.Content!.ReadAsStringAsync().Result;
      return FakeTivApi.Json("{\"success\":true,\"changes\":[{\"description\":\"Done\"}],\"budget\":" + edited + "}");
    });
    await using var host = await McpTestHost.StartAsync(api, agentApi);

    var response = await CallTool(host, McpTestHost.CreateToken(), name, arguments);

    Assert.Equal($"{McpTestHost.TivAgentApiBaseUrl}/budget-agent/apply-tool", agentApi.SingleRequest.RequestUri!.AbsoluteUri);
    Assert.Single(api.Requests, request => request.Method == HttpMethod.Put);
    return (response, JsonDocument.Parse(sentToAgent!).RootElement.Clone());
  }

  [Fact]
  public async Task Recording_transactions_as_combined_sends_them_to_one_tool_and_saves_once()
  {
    var (response, sent) = await CallEditTool(
      "add_actuals",
      new
      {
        year = 2026,
        month = 11,
        combined = true,
        actuals = new object[]
        {
          new
          {
            itemDescription = "Groceries",
            amount = 90,
            description = "Costco",
            date = "2026-11-22",
          },
          new
          {
            itemDescription = "Household",
            amount = 30,
            description = "Costco",
            date = "2026-11-22",
          },
        },
      }
    );

    Assert.False(IsError(response));
    Assert.Equal("Saved. Done", ResultText(response));
    Assert.Equal("add_combined_actuals", sent.GetProperty("tool").GetString());
    var entries = sent.GetProperty("arguments").GetProperty("actuals");
    Assert.Equal(2, entries.GetArrayLength());
    Assert.Equal("Household", entries[1].GetProperty("item_description").GetString());
    Assert.Equal(30m, entries[1].GetProperty("amount").GetDecimal());
    Assert.False(entries[1].TryGetProperty("account_link_id", out _));
  }

  [Fact]
  public async Task Splitting_a_transaction_sends_its_lines_under_the_agent_apis_names()
  {
    var (response, sent) = await CallEditTool(
      "split_actual",
      new
      {
        year = 2026,
        month = 11,
        itemDescription = "Groceries",
        actualDescription = "Walgreens",
        splits = new object[] { new { itemDescription = "Medicine", amount = 12.34 } },
      }
    );

    Assert.False(IsError(response));
    Assert.Equal("split_actual", sent.GetProperty("tool").GetString());
    var arguments = sent.GetProperty("arguments");
    Assert.Equal("Walgreens", arguments.GetProperty("actual_description").GetString());
    var line = Assert.Single(arguments.GetProperty("splits").EnumerateArray());
    Assert.Equal("Medicine", line.GetProperty("item_description").GetString());
    Assert.Equal(12.34m, line.GetProperty("amount").GetDecimal());
    Assert.False(line.TryGetProperty("description", out _));
  }

  [Theory]
  [InlineData("combine_actuals")]
  [InlineData("separate_actuals")]
  public async Task Combining_and_separating_name_each_transaction_under_the_agent_apis_names(string toolName)
  {
    var (response, sent) = await CallEditTool(
      toolName,
      new
      {
        year = 2026,
        month = 11,
        actuals = new object[]
        {
          new
          {
            itemDescription = "Groceries",
            actualDescription = "Check 101",
            actualAmount = 60,
          },
          new { itemDescription = "Household", actualDescription = "Check 101" },
        },
      }
    );

    Assert.False(IsError(response));
    Assert.Equal(toolName, sent.GetProperty("tool").GetString());
    var named = sent.GetProperty("arguments").GetProperty("actuals");
    Assert.Equal(2, named.GetArrayLength());
    Assert.Equal("Check 101", named[0].GetProperty("actual_description").GetString());
    Assert.Equal(60m, named[0].GetProperty("actual_amount").GetDecimal());
    Assert.False(named[1].TryGetProperty("actual_amount", out _));
  }

  [Fact]
  public async Task Creating_a_budget_copies_the_month_before_as_the_signed_in_user()
  {
    string? sent = null;
    var api = new FakeTivApi(request =>
    {
      if (request.Method == HttpMethod.Post)
      {
        sent = request.Content!.ReadAsStringAsync().Result;
        return FakeTivApi.Json("""{"id":"b-2","isNew":false}""");
      }
      return FakeTivApi.Json("""{"id":"b-1","isNew":false}""");
    });
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(host, token, "create_budget", new { year = 2026, month = 12 });

    Assert.False(IsError(response));
    Assert.StartsWith("Created the budget for 2026-12 as a copy of 2026-11", ResultText(response));
    Assert.Equal(
      [$"{McpTestHost.TivApiBaseUrl}/budgeting/budgets/default/2026/11", $"{McpTestHost.TivApiBaseUrl}/budgeting/budgets/copy"],
      api.Requests.Select(request => request.RequestUri!.AbsoluteUri)
    );
    Assert.Equal("b-1", JsonDocument.Parse(sent!).RootElement.GetProperty("sourceId").GetString());
    Assert.All(api.Requests, request => Assert.Equal(token, request.Headers.Authorization!.Parameter));
  }

  [Fact]
  public async Task Verify_account_transactions_posts_to_the_api_as_the_user_and_returns_its_answer()
  {
    string? sent = null;
    var api = new FakeTivApi(request =>
    {
      sent = request.Content!.ReadAsStringAsync().Result;
      return FakeTivApi.Json("""{"accountName":"James Discover Card","markedCount":12,"remainingInEarlierMonthsCount":3}""");
    });
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(
      host,
      token,
      "verify_account_transactions",
      new
      {
        account = "James Discover Card",
        year = 2026,
        month = 10,
        throughDay = 25,
      }
    );

    Assert.False(IsError(response));
    Assert.Contains("\"markedCount\":12", ResultText(response));
    var request = Assert.Single(api.Requests);
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/accounting/accounts/verify-transactions", request.RequestUri!.AbsoluteUri);
    Assert.Equal(token, request.Headers.Authorization!.Parameter);
    Assert.Equal("""{"accountName":"James Discover Card","year":2026,"month":10,"throughDay":25,"verified":true,"dryRun":false}""", sent);
  }

  [Theory]
  [InlineData(HttpStatusCode.Conflict, "Account month 2026-10 is closed. Closed months are read-only: reopen it before unverifying its transactions.")]
  [InlineData(HttpStatusCode.NotFound, "No account is named 'Discover'. The accounts are: 'James Discover Card', 'Checking'.")]
  [InlineData(HttpStatusCode.BadRequest, "2 accounts are named 'Checking'. Give the id of the one meant: a, b.")]
  public async Task Verify_account_transactions_passes_on_the_apis_refusal(HttpStatusCode status, string reason)
  {
    var body = JsonSerializer.Serialize(new { StatusCode = (int)status, Message = reason });
    var api = new FakeTivApi(_ => FakeTivApi.Json(body, status));
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(
      host,
      McpTestHost.CreateToken(),
      "verify_account_transactions",
      new
      {
        account = "Discover",
        year = 2026,
        month = 10,
        verified = false,
      }
    );

    Assert.True(IsError(response));
    Assert.Contains(reason, ResultText(response));
  }

  [Fact]
  public async Task Creating_a_budget_from_wizard_answers_posts_them_as_the_signed_in_user()
  {
    string? sent = null;
    var api = new FakeTivApi(request =>
    {
      sent = request.Content!.ReadAsStringAsync().Result;
      return FakeTivApi.Json("""{"id":"b-2","isNew":false,"estimatedIncome":4200,"estimatedSpending":600}""");
    });
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(
      host,
      token,
      "create_budget_from_answers",
      new
      {
        year = 2026,
        month = 12,
        answers = new
        {
          paycheckAmount = 2100,
          paycheckCount = 2,
          groceriesAmount = 600,
        },
      }
    );

    Assert.False(IsError(response));
    Assert.StartsWith("Created the budget for 2026-12 from the wizard answers. Estimated income is 4200.00 and estimated spending is 600.00 a month.", ResultText(response));
    var request = Assert.Single(api.Requests);
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.Equal($"{McpTestHost.TivApiBaseUrl}/budgeting/budgets/createNewBudget", request.RequestUri!.AbsoluteUri);
    Assert.Equal(token, request.Headers.Authorization!.Parameter);
    var body = JsonDocument.Parse(sent!).RootElement;
    Assert.Equal("default", body.GetProperty("description").GetString());
    var questions = body.GetProperty("budgetWizardQuestion");
    Assert.True(questions.GetProperty("receivePaychecks").GetBoolean());
    Assert.Equal(2, questions.GetProperty("paycheckCount").GetInt32());
    Assert.Equal(600m, questions.GetProperty("groceriesAmount").GetDecimal());
    Assert.False(questions.GetProperty("payMortgage").GetBoolean());
  }

  [Fact]
  public async Task The_wizard_refuses_a_month_that_already_has_a_budget_in_the_apis_words()
  {
    var api = FakeTivApi.Returning("\"A budget named 'default' already exists for 2026-12.\"", HttpStatusCode.Conflict);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(
      host,
      McpTestHost.CreateToken(),
      "create_budget_from_answers",
      new
      {
        year = 2026,
        month = 12,
        answers = new { groceriesAmount = 600 },
      }
    );

    Assert.True(IsError(response));
    Assert.Contains("A budget named 'default' already exists for 2026-12.", ResultText(response));
  }

  [Fact]
  public async Task The_wizard_questions_are_listed_without_calling_the_api_and_the_answers_carry_them_too()
  {
    var api = FakeTivApi.Returning("{}");
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(host, token, "get_budget_wizard_questions", new { });
    var tools = await Rpc(host, token, "tools/list");

    Assert.False(IsError(response));
    Assert.Contains("Do you pay for groceries?", ResultText(response));
    Assert.Empty(api.Requests);
    // The create tool's own argument schema words each answer as its question.
    var schema = tools
      .GetProperty("result")
      .GetProperty("tools")
      .EnumerateArray()
      .Single(tool => tool.GetProperty("name").GetString() == "create_budget_from_answers")
      .GetProperty("inputSchema")
      .GetRawText();
    Assert.Contains("Do you pay for groceries?", schema);
    Assert.Contains("groceriesAmount", schema);
    Assert.Contains("paycheckCount", schema);
  }

  [Fact]
  public async Task When_the_month_already_has_a_budget_the_user_is_told_so()
  {
    var api = new FakeTivApi(request =>
      request.Method == HttpMethod.Post ? FakeTivApi.Json("\"A budget named 'default' already exists for 2026-12.\"", HttpStatusCode.Conflict) : FakeTivApi.Json("""{"id":"b-1","isNew":false}""")
    );
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "create_budget", new { year = 2026, month = 12 });

    Assert.True(IsError(response));
    Assert.Contains("A budget named 'default' already exists for 2026-12.", ResultText(response));
  }

  [Fact]
  public async Task A_user_below_the_level_a_tool_needs_is_told_what_unlocks_it()
  {
    var api = FakeTivApi.Returning("{\"StatusCode\":403,\"Message\":\"This feature is unlocked at level 4 (price trending).\"}", HttpStatusCode.Forbidden);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "get_item_trends", new { itemIds = new[] { "11111111-1111-1111-1111-111111111111" } });

    Assert.True(IsError(response));
    Assert.EndsWith("trackItsValue refused this request: This feature is unlocked at level 4 (price trending).", ResultText(response));
    Assert.Equal("?continuanceIds=11111111-1111-1111-1111-111111111111", api.SingleRequest.RequestUri!.Query);
  }

  [Fact]
  public async Task A_save_that_faults_tells_the_assistant_the_step_the_service_and_one_reference_for_the_whole_call()
  {
    var api = new FakeTivApi(request =>
      request.Method == HttpMethod.Put
        ? FakeTivApi.Json("{\"StatusCode\":500,\"Message\":\"Internal Server Error\"}", HttpStatusCode.InternalServerError)
        : FakeTivApi.Json(request.RequestUri!.AbsolutePath.EndsWith("/budgeting/templates") ? "[]" : "{\"id\":\"b-1\",\"isNew\":false}")
    );
    var agentApi = FakeTivApi.Returning("{\"success\":true,\"changes\":[],\"budget\":{\"id\":\"b-1\"}}");
    await using var host = await McpTestHost.StartAsync(api, agentApi);

    var response = await CallTool(
      host,
      McpTestHost.CreateToken(),
      "add_actual",
      new
      {
        year = 2026,
        month = 9,
        itemDescription = "Restaurants",
        amount = 28.17,
        description = "Taco Bell",
        date = "2026-09-22",
      }
    );

    Assert.True(IsError(response));
    var references = api.Requests.Concat(agentApi.Requests).Select(request => request.Headers.GetValues("X-Request-Id").Single()).Distinct().ToList();
    var reference = Assert.Single(references);
    Assert.Matches("^[0-9a-f]{8}$", reference);
    Assert.EndsWith(
      $"Saving the budget failed. trackItsValue ran into a problem of its own (status 500). Try again later. Reference {reference} (budget API). "
        + "The save may or may not have gone through. Read the budget again before retrying, so nothing is added twice.",
      ResultText(response)
    );
  }

  [Fact]
  public async Task Two_tool_calls_get_two_references()
  {
    var api = FakeTivApi.Returning("[]");
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    await CallTool(host, token, "list_accounts", new { });
    await CallTool(host, token, "list_accounts", new { });

    Assert.Equal(2, api.Requests.Select(request => request.Headers.GetValues("X-Request-Id").Single()).Distinct().Count());
  }

  [Fact]
  public async Task An_assistant_is_told_on_connecting_how_to_read_a_failure()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(
      host,
      McpTestHost.CreateToken(),
      "initialize",
      new
      {
        protocolVersion = "2025-06-18",
        capabilities = new { },
        clientInfo = new { name = "test", version = "1" },
      }
    );

    var instructions = response.GetProperty("result").GetProperty("instructions").GetString();
    Assert.Contains("'Nothing was saved' means the budget is unchanged", instructions);
    Assert.Contains("'The save may or may not have gone through' means the outcome is unknown", instructions);
    Assert.Contains("tell the user that reference exactly", instructions);
    Assert.Contains("use add_actuals, not add_actual repeatedly", instructions);
    Assert.Contains("create_budget makes one", instructions);
    Assert.Contains("ask them the questions from get_budget_wizard_questions and pass their answers to create_budget_from_answers", instructions);
  }

  [Fact]
  public async Task Every_tool_that_saves_a_budget_edit_says_what_to_do_when_the_save_is_in_doubt()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");

    var descriptions = response
      .GetProperty("result")
      .GetProperty("tools")
      .EnumerateArray()
      .ToDictionary(tool => tool.GetProperty("name").GetString()!, tool => tool.GetProperty("description").GetString()!);
    // create_budget and create_budget_from_answers save through different calls, which either make the whole budget or nothing.
    // verify_account_transactions saves no budget, and says itself that repeating it is safe.
    Assert.All(
      // The holdings tools save no budget either: each is one request the API saves whole or refuses.
      // use_finances saves nothing of the budget: it records where the assistant works.
      WriteTools.Except(["create_budget", "create_budget_from_answers", "verify_account_transactions", "use_finances"]).Except(AccountManagementTools).Except(HoldingEditTools).Except(RecurrenceEditTools),
      name => Assert.Contains("check with get_budget_summary before retrying", descriptions[name])
    );
    // The account tools that save through the account page's Save say the same about the accounts.
    Assert.All(
      AccountManagementTools.Except(["create_account", "set_account_balance", "set_up_account_interest", "close_account_month", "reopen_account_month"]),
      name => Assert.Contains("check with get_accounts_summary before retrying", descriptions[name])
    );
    Assert.Contains("check with get_account_recurrences before retrying", descriptions["set_up_account_interest"]);
    Assert.Contains("check with list_accounts before retrying", descriptions["create_account"]);
    Assert.Contains("use add_actuals instead", descriptions["add_actual"]);
    Assert.Contains("Repeating a call is safe", descriptions["verify_account_transactions"]);
  }

  [Fact]
  public async Task Every_tool_the_instructions_name_exists()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await Rpc(host, McpTestHost.CreateToken(), "tools/list");

    var names = response.GetProperty("result").GetProperty("tools").EnumerateArray().Select(tool => tool.GetProperty("name").GetString()!).ToHashSet();
    var named = System.Text.RegularExpressions.Regex.Matches(tivMcp.Api.Constants.ServerInstructions.Text, "\\b[a-z]+(_[a-z]+)+\\b").Select(match => match.Value).Distinct().ToList();
    Assert.NotEmpty(named);
    Assert.All(named, name => Assert.Contains(name, names));
  }

  // ---- The monthly tool call allowance ----

  private const string AllowanceUsedUp = """{"allowed":false,"tier":"free","resetAtUtc":"2026-12-01T00:00:00Z","dimensions":[{"name":"calls","used":2000,"limit":2000}]}""";

  [Fact]
  public async Task A_tool_call_is_checked_against_the_allowance_first_and_counted_after_as_the_same_user()
  {
    var api = FakeTivApi.Returning("[]");
    await using var host = await McpTestHost.StartAsync(api);
    var token = McpTestHost.CreateToken();

    var response = await CallTool(host, token, "list_accounts", new { });

    Assert.False(IsError(response));
    Assert.Equal(
      [(HttpMethod.Get, $"{McpTestHost.TivApiBaseUrl}/usage/check?bucket=mcp-tool"), (HttpMethod.Post, $"{McpTestHost.TivApiBaseUrl}/usage/record")],
      api.UsageRequests.Select(request => (request.Method, request.RequestUri!.AbsoluteUri))
    );
    Assert.All(api.UsageRequests, request => Assert.Equal(token, request.Headers.Authorization!.Parameter));
    Assert.Single(api.Requests);
  }

  [Fact]
  public async Task When_the_allowance_is_used_up_the_tool_does_not_run_and_the_assistant_is_told_why()
  {
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json(AllowanceUsedUp);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "list_accounts", new { });

    Assert.True(IsError(response));
    Assert.Equal(
      "This month's assistant tool calls are used up: 2,000 are included in the free plan. The count starts again on December 1, 2026 (UTC). "
        + "Nothing was done, and retrying before then will not help. A paid plan includes more.",
      ResultText(response)
    );
    Assert.Empty(api.Requests);
    Assert.Equal(HttpMethod.Get, Assert.Single(api.UsageRequests).Method);
  }

  [Fact]
  public async Task A_tool_call_that_fails_is_not_counted()
  {
    var api = FakeTivApi.Returning("{}", HttpStatusCode.Forbidden);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "list_accounts", new { });

    Assert.True(IsError(response));
    Assert.DoesNotContain(api.UsageRequests, request => request.Method == HttpMethod.Post);
  }

  [Fact]
  public async Task A_bad_argument_is_not_counted()
  {
    var api = FakeTivApi.Returning("{}");
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "get_accounts_overview", new { year = 2026, month = 13 });

    Assert.True(IsError(response));
    Assert.DoesNotContain(api.UsageRequests, request => request.Method == HttpMethod.Post);
  }

  [Fact]
  public async Task When_the_allowance_cannot_be_checked_the_tool_still_runs()
  {
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json("{}", HttpStatusCode.ServiceUnavailable);
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "list_accounts", new { });

    Assert.False(IsError(response));
    Assert.Equal("[]", ResultText(response));
  }

  [Fact]
  public async Task Where_tool_calls_are_not_counted_the_allowance_is_neither_asked_about_nor_used()
  {
    // The copy for the in-app advisor: even an allowance that is used up does not stop a tool there.
    var api = FakeTivApi.Returning("[]");
    api.RespondToUsage = _ => FakeTivApi.Json(AllowanceUsedUp);
    await using var host = await McpTestHost.StartAsync(api, settings: new Dictionary<string, string?> { ["MCPAPP:METERTOOLCALLS"] = "false" });

    var response = await CallTool(host, McpTestHost.CreateToken(), "list_accounts", new { });

    Assert.False(IsError(response));
    Assert.Equal("[]", ResultText(response));
    Assert.Empty(api.UsageRequests);
    Assert.Single(api.Requests);
  }

  [Fact]
  public async Task Confirming_the_connection_is_not_counted_and_asks_the_api_nothing()
  {
    var api = FakeTivApi.Returning("{}");
    await using var host = await McpTestHost.StartAsync(api);

    var response = await CallTool(host, McpTestHost.CreateToken(), "get_server_info", new { });

    Assert.False(IsError(response));
    Assert.Empty(api.UsageRequests);
    Assert.Empty(api.Requests);
  }
}
