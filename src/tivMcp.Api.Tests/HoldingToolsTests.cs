using ModelContextProtocol;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class HoldingToolsTests
{
  private const string AccountId = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
  private const string OtherId = "9b2d3c4e-1a2b-4c5d-8e9f-0a1b2c3d4e5f";

  private readonly FakeTivApiClient _api = new();

  [Fact]
  public async Task GetHoldingsOverview_reads_the_latest_picture()
  {
    _api.JsonToReturn = """{"accounts":[],"totalValue":0}""";

    var result = await new HoldingTools(_api).GetHoldingsOverview();

    var call = Assert.Single(_api.Calls);
    Assert.Equal("tracking/holdings/overview", call.Path);
    Assert.Null(call.Query);
    Assert.Equal(_api.JsonToReturn, result);
  }

  [Fact]
  public async Task GetHoldingsOverview_values_as_of_a_day_when_one_is_given()
  {
    await new HoldingTools(_api).GetHoldingsOverview(" 2026-03-15 ");

    var call = Assert.Single(_api.Calls);
    Assert.Equal("tracking/holdings/all-as-of", call.Path);
    Assert.Equal("2026-03-15", call.Query!["date"]);
  }

  [Theory]
  [InlineData("15/03/2026")]
  [InlineData("2026-02-30")]
  [InlineData("yesterday")]
  public async Task GetHoldingsOverview_rejects_a_date_that_is_not_one_without_calling_the_api(string asOfDate)
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingTools(_api).GetHoldingsOverview(asOfDate));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetHoldingsForMonth_asks_for_the_month()
  {
    await new HoldingTools(_api).GetHoldingsForMonth(2026, 11);

    Assert.Equal("tracking/holdings/all/2026/11", Assert.Single(_api.Calls).Path);
  }

  [Theory]
  [InlineData(1999, 6)]
  [InlineData(2026, 0)]
  [InlineData(2026, 13)]
  public async Task GetHoldingsForMonth_rejects_an_impossible_month_without_calling_the_api(int year, int month)
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingTools(_api).GetHoldingsForMonth(year, month));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetAccountHoldings_reads_one_account_at_the_latest_prices()
  {
    await new HoldingTools(_api).GetAccountHoldings(AccountId.ToUpperInvariant());

    var call = Assert.Single(_api.Calls);
    Assert.Equal($"tracking/holdings/account/{AccountId}", call.Path);
    Assert.Null(call.Query);
  }

  [Fact]
  public async Task GetAccountHoldings_values_a_month_when_year_and_month_are_given()
  {
    await new HoldingTools(_api).GetAccountHoldings(AccountId, 2026, 4);

    var call = Assert.Single(_api.Calls);
    Assert.Equal($"tracking/holdings/account/{AccountId}", call.Path);
    Assert.Equal("2026", call.Query!["year"]);
    Assert.Equal("4", call.Query!["month"]);
  }

  [Theory]
  [InlineData(2026, null)]
  [InlineData(null, 4)]
  [InlineData(2026, 13)]
  public async Task GetAccountHoldings_rejects_half_a_month_or_an_impossible_one(int? year, int? month)
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingTools(_api).GetAccountHoldings(AccountId, year, month));

    Assert.Empty(_api.Calls);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("Brokerage")]
  [InlineData("../../user/status")]
  [InlineData("00000000-0000-0000-0000-000000000000")]
  public async Task Tools_that_take_an_id_reject_anything_that_is_not_one_without_calling_the_api(string? id)
  {
    var tools = new HoldingTools(_api);

    await Assert.ThrowsAsync<McpException>(() => tools.GetAccountHoldings(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.ListHoldingSales(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.GetHoldingSaleLines(id!));
    await Assert.ThrowsAsync<McpException>(() => tools.GetAccountHoldingsJournal(id!));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task ListWatchedHoldings_reads_the_watched_list()
  {
    await new HoldingTools(_api).ListWatchedHoldings();

    Assert.Equal("tracking/holdings/watched", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task ListHoldingSales_asks_for_the_account()
  {
    await new HoldingTools(_api).ListHoldingSales(AccountId);

    var call = Assert.Single(_api.Calls);
    Assert.Equal("tracking/holdings/sales", call.Path);
    Assert.Equal(AccountId, Assert.Single(call.Query!).Value);
    Assert.Equal("accountId", Assert.Single(call.Query!).Key);
  }

  [Fact]
  public async Task ListHoldingSales_can_be_narrowed_to_one_asset()
  {
    await new HoldingTools(_api).ListHoldingSales(AccountId, OtherId);

    var call = Assert.Single(_api.Calls);
    Assert.Equal(AccountId, call.Query!["accountId"]);
    Assert.Equal(OtherId, call.Query!["assetDefinitionId"]);
  }

  [Fact]
  public async Task ListHoldingSales_rejects_an_asset_id_that_is_not_one()
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingTools(_api).ListHoldingSales(AccountId, "MU"));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetHoldingSaleLines_reads_the_lots_of_one_sale()
  {
    await new HoldingTools(_api).GetHoldingSaleLines(OtherId);

    Assert.Equal($"tracking/holdings/sales/{OtherId}/lines", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task ListHoldingsTaxYears_reads_the_years()
  {
    _api.JsonToReturn = "[2026,2025]";

    var result = await new HoldingTools(_api).ListHoldingsTaxYears();

    Assert.Equal("tracking/holdings/tax-years", Assert.Single(_api.Calls).Path);
    Assert.Equal("[2026,2025]", result);
  }

  [Fact]
  public async Task GetHoldingsTaxSummary_asks_for_the_year()
  {
    await new HoldingTools(_api).GetHoldingsTaxSummary(2026);

    Assert.Equal("tracking/holdings/tax-summary/2026", Assert.Single(_api.Calls).Path);
  }

  [Fact]
  public async Task GetHoldingsTaxSummary_rejects_an_impossible_year_without_calling_the_api()
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingTools(_api).GetHoldingsTaxSummary(1999));

    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task GetAccountHoldingsJournal_reads_the_accounts_journal()
  {
    await new HoldingTools(_api).GetAccountHoldingsJournal(AccountId);

    Assert.Equal($"tracking/holdings/account/{AccountId}/journal", Assert.Single(_api.Calls).Path);
  }
}
