using System.Text.Json;
using ModelContextProtocol;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class HoldingEditToolsTests
{
  private const string AccountId = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
  private const string AssetId = "9b2d3c4e-1a2b-4c5d-8e9f-0a1b2c3d4e5f";
  private const string HoldingId = "0f8fad5b-d9cb-469f-a165-70867728950e";

  private readonly FakeTivApiClient _api = new();

  private static JsonElement Body(string json) => JsonDocument.Parse(json).RootElement;

  [Fact]
  public async Task LookupAsset_asks_for_the_symbol_in_capitals()
  {
    _api.JsonToReturn = """{"id":"9b2d3c4e-1a2b-4c5d-8e9f-0a1b2c3d4e5f","symbol":"MU"}""";

    var result = await new HoldingEditTools(_api).LookupAsset(" mu ");

    var (path, body) = Assert.Single(_api.Posts);
    Assert.Equal("tracking/assets/definitions/lookup", path);
    Assert.Equal("MU", Body(body).GetProperty("symbol").GetString());
    Assert.Equal(JsonValueKind.Null, Body(body).GetProperty("assetClassId").ValueKind);
    Assert.Equal(_api.JsonToReturn, result);
  }

  [Fact]
  public async Task LookupAsset_can_name_the_class()
  {
    await new HoldingEditTools(_api).LookupAsset("BTC", 3);

    Assert.Equal(3, Body(Assert.Single(_api.Posts).Body).GetProperty("assetClassId").GetInt32());
  }

  [Theory]
  [InlineData("", null)]
  [InlineData("MU NVDA", null)]
  [InlineData("ASYMBOLTHATISFARTOOLONG", null)]
  [InlineData("MU", 0)]
  public async Task LookupAsset_rejects_what_is_not_one_symbol_without_calling_the_api(string symbol, int? assetClassId)
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingEditTools(_api).LookupAsset(symbol, assetClassId));

    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task AddHolding_posts_the_lot_as_the_api_reads_it()
  {
    await new HoldingEditTools(_api).AddHolding(AssetId, 200m, 19000m, AccountId, "2026-03-15", 95m, "Bought", " Brokerage ", " first lot ", true);

    var (path, json) = Assert.Single(_api.Posts);
    Assert.Equal("tracking/holdings", path);
    var body = Body(json);
    Assert.Equal(AccountId, body.GetProperty("accountId").GetString());
    Assert.Equal(AssetId, body.GetProperty("assetDefinitionId").GetString());
    Assert.Equal(200m, body.GetProperty("quantity").GetDecimal());
    Assert.Equal(19000m, body.GetProperty("costBasis").GetDecimal());
    Assert.Equal("2026-03-15", body.GetProperty("purchaseDate").GetString());
    Assert.Equal(95m, body.GetProperty("purchasePrice").GetDecimal());
    Assert.Equal("bought", body.GetProperty("origin").GetString());
    Assert.Equal("Brokerage", body.GetProperty("lotLabel").GetString());
    Assert.Equal("first lot", body.GetProperty("notes").GetString());
    Assert.True(body.GetProperty("createOffsetActual").GetBoolean());
  }

  [Fact]
  public async Task AddHolding_with_only_what_is_needed_leaves_the_rest_to_the_api()
  {
    await new HoldingEditTools(_api).AddHolding(AssetId, 0.5m, 0m, AccountId);

    var body = Body(Assert.Single(_api.Posts).Body);
    Assert.Equal(0.5m, body.GetProperty("quantity").GetDecimal());
    Assert.Equal(0m, body.GetProperty("costBasis").GetDecimal());
    Assert.False(body.GetProperty("createOffsetActual").GetBoolean());
    foreach (var name in new[] { "purchaseDate", "purchasePrice", "origin", "lotLabel", "notes" })
    {
      Assert.Equal(JsonValueKind.Null, body.GetProperty(name).ValueKind);
    }
  }

  [Fact]
  public async Task AddHolding_without_an_account_adds_a_watched_asset()
  {
    await new HoldingEditTools(_api).AddHolding(AssetId, 10m, 1000m);

    Assert.Equal(JsonValueKind.Null, Body(Assert.Single(_api.Posts).Body).GetProperty("accountId").ValueKind);
  }

  [Fact]
  public async Task AddHolding_will_not_record_a_withdrawal_for_a_watched_asset()
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingEditTools(_api).AddHolding(AssetId, 10m, 1000m, recordWithdrawal: true));

    Assert.Empty(_api.Posts);
  }

  [Theory]
  [InlineData("MU", 10, 1000, null, null, null)]
  [InlineData(AssetId, 0, 1000, null, null, null)]
  [InlineData(AssetId, -1, 1000, null, null, null)]
  [InlineData(AssetId, 10, -1, null, null, null)]
  [InlineData(AssetId, 10, 1000, -5, null, null)]
  [InlineData(AssetId, 10, 1000, null, "15/03/2026", null)]
  [InlineData(AssetId, 10, 1000, null, null, "found")]
  public async Task AddHolding_rejects_arguments_that_cannot_be_without_calling_the_api(string assetId, int quantity, int costBasis, int? purchasePrice, string? purchaseDate, string? origin)
  {
    var tools = new HoldingEditTools(_api);

    await Assert.ThrowsAsync<McpException>(() => tools.AddHolding(assetId, quantity, costBasis, AccountId, purchaseDate, purchasePrice, origin));

    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task AddHolding_rejects_an_account_id_that_is_not_one()
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingEditTools(_api).AddHolding(AssetId, 10m, 1000m, "Brokerage"));

    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task UpdateHolding_puts_every_field_of_the_lot()
  {
    await new HoldingEditTools(_api).UpdateHolding(HoldingId.ToUpperInvariant(), 150m, 14250m, "2026-03-15", 95m, "gift", "Brokerage", "trimmed");

    var (path, json) = Assert.Single(_api.Puts);
    Assert.Equal($"tracking/holdings/{HoldingId}", path);
    var body = Body(json);
    Assert.Equal(150m, body.GetProperty("quantity").GetDecimal());
    Assert.Equal(14250m, body.GetProperty("costBasis").GetDecimal());
    Assert.Equal("2026-03-15", body.GetProperty("purchaseDate").GetString());
    Assert.Equal(95m, body.GetProperty("purchasePrice").GetDecimal());
    Assert.Equal("gift", body.GetProperty("origin").GetString());
    Assert.Equal("Brokerage", body.GetProperty("lotLabel").GetString());
    Assert.Equal("trimmed", body.GetProperty("notes").GetString());
    Assert.False(body.TryGetProperty("accountId", out _));
  }

  [Theory]
  [InlineData("the Micron lot", 10, 1000)]
  [InlineData(HoldingId, 0, 1000)]
  [InlineData(HoldingId, 10, -1)]
  public async Task UpdateHolding_rejects_arguments_that_cannot_be_without_calling_the_api(string holdingId, int quantity, int costBasis)
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingEditTools(_api).UpdateHolding(holdingId, quantity, costBasis));

    Assert.Empty(_api.Puts);
  }

  [Fact]
  public async Task RemoveHolding_deletes_the_lot_and_says_so()
  {
    var result = await new HoldingEditTools(_api).RemoveHolding(HoldingId);

    Assert.Equal($"tracking/holdings/{HoldingId}", Assert.Single(_api.Deletes).Path);
    Assert.Equal($"Holding {HoldingId} was removed.", result);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("all of them")]
  [InlineData("../../user/status")]
  public async Task RemoveHolding_rejects_an_id_that_is_not_one_without_calling_the_api(string? holdingId)
  {
    await Assert.ThrowsAsync<McpException>(() => new HoldingEditTools(_api).RemoveHolding(holdingId!));

    Assert.Empty(_api.Deletes);
  }
}
