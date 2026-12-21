using ModelContextProtocol;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class PlanningToolsTests
{
  private const string Id = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";

  private readonly FakeTivApiClient _api = new();

  [Fact]
  public async Task ListRecurrences_reads_everything_that_repeats()
  {
    _api.JsonToReturn = """[{"description":"Paycheck"}]""";

    var result = await new PlanningTools(_api).ListRecurrences();

    Assert.Equal("accounting/recurrences", Assert.Single(_api.Calls).Path);
    Assert.Equal(_api.JsonToReturn, result);
  }

  [Fact]
  public async Task GetAccountRecurrences_reads_one_accounts_rules()
  {
    await new PlanningTools(_api).GetAccountRecurrences(Id);

    Assert.Equal($"accounting/accounts/{Id}/recurrences", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task GetRecurrence_reads_one_rule()
  {
    await new PlanningTools(_api).GetRecurrence(Id);

    Assert.Equal($"accounting/recurrences/{Id}", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task GetRecurrenceExpectedAmount_asks_for_the_month()
  {
    _api.JsonToReturn = "412.37";

    var result = await new PlanningTools(_api).GetRecurrenceExpectedAmount(Id, 2027, 3);

    Assert.Equal($"accounting/recurrences/{Id}/expected/2027/3", Assert.Single(_api.Calls).Path);
    Assert.Equal("412.37", result);
  }

  [Theory]
  [InlineData(1999, 3)]
  [InlineData(2027, 0)]
  [InlineData(2027, 13)]
  public async Task GetRecurrenceExpectedAmount_rejects_an_impossible_month_without_calling_the_api(int year, int month)
  {
    await Assert.ThrowsAsync<McpException>(() => new PlanningTools(_api).GetRecurrenceExpectedAmount(Id, year, month));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetDebtPayoffPlan_returns_the_plan()
  {
    _api.JsonToReturn = """{"strategy":1,"status":0}""";

    var result = await new PlanningTools(_api).GetDebtPayoffPlan();

    Assert.Equal("budgeting/debt-snowball/plans/active", Assert.Single(_api.Calls).Path);
    Assert.Equal(_api.JsonToReturn, result);
  }

  [Theory]
  [InlineData("")]
  [InlineData("  ")]
  public async Task GetDebtPayoffPlan_says_so_when_the_user_has_no_plan(string nothing)
  {
    // The API answers 204 with no body when no plan was adopted; an assistant must not get an empty answer.
    _api.JsonToReturn = nothing;

    var result = await new PlanningTools(_api).GetDebtPayoffPlan();

    Assert.Equal("The user has no active debt payoff plan.", result);
  }

  [Fact]
  public async Task GetAccountMonthlyDeposits_looks_back_six_months_by_default()
  {
    await new PlanningTools(_api).GetAccountMonthlyDeposits(Id, 2026, 12);

    var call = Assert.Single(_api.Calls);
    Assert.Equal($"accounting/accounts/{Id}/monthly-deposits", call.Path);
    Assert.Equal("2026", call.Query!["beforeYear"]);
    Assert.Equal("12", call.Query!["beforeMonth"]);
    Assert.Equal("6", call.Query!["months"]);
  }

  [Theory]
  [InlineData(2026, 12, 0)]
  [InlineData(2026, 12, 37)]
  [InlineData(2026, 13, 6)]
  [InlineData(1999, 12, 6)]
  public async Task GetAccountMonthlyDeposits_rejects_arguments_out_of_range_without_calling_the_api(int year, int month, int months)
  {
    await Assert.ThrowsAsync<McpException>(() => new PlanningTools(_api).GetAccountMonthlyDeposits(Id, year, month, months));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetAccountActivityMonths_reads_the_accounts_months()
  {
    await new PlanningTools(_api).GetAccountActivityMonths(Id);

    Assert.Equal($"accounting/accounts/{Id}/actual-months", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task GetCategoryTrends_asks_for_the_category()
  {
    await new PlanningTools(_api).GetCategoryTrends(Id);

    var call = Assert.Single(_api.Calls);
    Assert.Equal("budgeting/lineage/category-trends", call.Path);
    Assert.Equal(Id, Assert.Single(call.Query!).Value);
    Assert.Equal("categoryTemplateId", Assert.Single(call.Query!).Key);
  }

  [Fact]
  public async Task ListTrendGroupings_reads_the_saved_selections()
  {
    await new PlanningTools(_api).ListTrendGroupings();

    Assert.Equal("budgeting/lineage/groupings", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task ListNotifications_asks_for_the_twenty_newest_not_yet_dismissed()
  {
    await new PlanningTools(_api).ListNotifications();

    var call = Assert.Single(_api.Calls);
    Assert.Equal("notifications", call.Path);
    Assert.Equal("true", call.Query!["unacknowledgedOnly"]);
    Assert.Equal("20", call.Query!["take"]);
  }

  [Fact]
  public async Task ListNotifications_can_include_dismissed_ones()
  {
    await new PlanningTools(_api).ListNotifications(false, 5);

    var call = Assert.Single(_api.Calls);
    Assert.Equal("false", call.Query!["unacknowledgedOnly"]);
    Assert.Equal("5", call.Query!["take"]);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(101)]
  public async Task ListNotifications_rejects_a_count_out_of_range_without_calling_the_api(int take)
  {
    await Assert.ThrowsAsync<McpException>(() => new PlanningTools(_api).ListNotifications(true, take));

    Assert.Empty(_api.Calls);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("Checking")]
  [InlineData("../../user/status")]
  public async Task Tools_that_take_an_id_reject_anything_that_is_not_one_without_calling_the_api(string? id)
  {
    var tools = new PlanningTools(_api);

    await Assert.ThrowsAsync<McpException>(() => tools.GetAccountRecurrences(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.GetRecurrence(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.GetRecurrenceExpectedAmount(id!, 2027, 3));
    await Assert.ThrowsAsync<McpException>(() => tools.GetAccountMonthlyDeposits(id!, 2026, 12));
    await Assert.ThrowsAsync<McpException>(() => tools.GetAccountActivityMonths(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.GetCategoryTrends(id!));

    Assert.Empty(_api.Calls);
  }
}

public class AssetToolsTests
{
  private const string Id = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
  private const string OtherId = "9b2d3c4e-1a2b-4c5d-8e9f-0a1b2c3d4e5f";

  private readonly FakeTivApiClient _api = new();

  [Fact]
  public async Task SearchAssets_asks_for_ten_matches_by_default()
  {
    await new AssetTools(_api).SearchAssets(" MU ");

    var call = Assert.Single(_api.Calls);
    Assert.Equal("tracking/assets/search", call.Path);
    Assert.Equal("MU", call.Query!["q"]);
    Assert.Equal("10", call.Query!["limit"]);
    Assert.False(call.Query!.ContainsKey("assetClassId"));
  }

  [Fact]
  public async Task SearchAssets_can_be_narrowed_to_a_class()
  {
    await new AssetTools(_api).SearchAssets("bitcoin", 3, 5);

    var call = Assert.Single(_api.Calls);
    Assert.Equal("3", call.Query!["assetClassId"]);
    Assert.Equal("5", call.Query!["limit"]);
  }

  [Theory]
  [InlineData("", null, 10)]
  [InlineData("MU", null, 0)]
  [InlineData("MU", null, 26)]
  [InlineData("MU", 0, 10)]
  public async Task SearchAssets_rejects_arguments_out_of_range_without_calling_the_api(string query, int? assetClassId, int limit)
  {
    await Assert.ThrowsAsync<McpException>(() => new AssetTools(_api).SearchAssets(query, assetClassId, limit));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task ListAssetClasses_reads_the_classes()
  {
    await new AssetTools(_api).ListAssetClasses();

    Assert.Equal("tracking/assets/classes", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task GetAssetPriceHistory_asks_for_the_range()
  {
    await new AssetTools(_api).GetAssetPriceHistory(Id, "2026-01-01", "2026-12-19");

    var call = Assert.Single(_api.Calls);
    Assert.Equal($"tracking/assets/definitions/{Id}/prices", call.Path);
    Assert.Equal("2026-01-01", call.Query!["fromDate"]);
    Assert.Equal("2026-12-19", call.Query!["toDate"]);
  }

  [Fact]
  public async Task GetAssetPriceHistory_runs_to_today_when_no_last_day_is_given()
  {
    await new AssetTools(_api).GetAssetPriceHistory(Id, "2026-01-01");

    var call = Assert.Single(_api.Calls);
    Assert.Equal("2026-01-01", call.Query!["fromDate"]);
    Assert.False(call.Query!.ContainsKey("toDate"));
  }

  [Theory]
  [InlineData(null, null)]
  [InlineData("", null)]
  [InlineData("last year", null)]
  [InlineData("2026-06-01", "2026-05-31")]
  [InlineData("2026-06-01", "soon")]
  public async Task GetAssetPriceHistory_needs_a_first_day_and_a_range_that_runs_forward(string? fromDate, string? toDate)
  {
    // Without a first day the API returns every price it has, decades of them for some assets.
    await Assert.ThrowsAsync<McpException>(() => new AssetTools(_api).GetAssetPriceHistory(Id, fromDate!, toDate));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetHolding_reads_one_holding()
  {
    await new AssetTools(_api).GetHolding(Id);

    Assert.Equal($"tracking/holdings/{Id}", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task GetHoldingJournal_reads_one_holdings_journal()
  {
    await new AssetTools(_api).GetHoldingJournal(Id);

    Assert.Equal($"tracking/holdings/{Id}/journal", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task ListOpenLots_asks_for_the_account_and_the_asset()
  {
    await new AssetTools(_api).ListOpenLots(Id, OtherId);

    var call = Assert.Single(_api.Calls);
    Assert.Equal("tracking/holdings/sales/lots", call.Path);
    Assert.Equal(Id, call.Query!["accountId"]);
    Assert.Equal(OtherId, call.Query!["assetDefinitionId"]);
    Assert.Equal(2, call.Query!.Count);
  }

  [Fact]
  public async Task ListOpenLots_can_value_the_lots_at_a_price_and_a_day()
  {
    await new AssetTools(_api).ListOpenLots(Id, OtherId, 101.5m, "2027-01-15");

    var call = Assert.Single(_api.Calls);
    Assert.Equal("101.5", call.Query!["price"]);
    Assert.Equal("2027-01-15", call.Query!["asOf"]);
  }

  [Theory]
  [InlineData(0, null)]
  [InlineData(-5, null)]
  [InlineData(null, "next week")]
  public async Task ListOpenLots_rejects_a_price_or_day_that_cannot_be_without_calling_the_api(int? price, string? asOf)
  {
    await Assert.ThrowsAsync<McpException>(() => new AssetTools(_api).ListOpenLots(Id, OtherId, price, asOf));

    Assert.Empty(_api.Calls);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("MU")]
  [InlineData("00000000-0000-0000-0000-000000000000")]
  public async Task Tools_that_take_an_id_reject_anything_that_is_not_one_without_calling_the_api(string? id)
  {
    var tools = new AssetTools(_api);

    await Assert.ThrowsAsync<McpException>(() => tools.GetAssetPriceHistory(id!, "2026-01-01"));
    await Assert.ThrowsAsync<McpException>(() => tools.GetHolding(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.GetHoldingJournal(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.ListOpenLots(id!, OtherId));
    await Assert.ThrowsAsync<McpException>(() => tools.ListOpenLots(OtherId, id!));

    Assert.Empty(_api.Calls);
  }
}
