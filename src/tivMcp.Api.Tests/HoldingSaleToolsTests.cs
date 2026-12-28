using System.Text.Json;
using ModelContextProtocol;
using tivMcp.Api.Models;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class HoldingSaleToolsTests
{
  private const string AccountId = "3f2504e0-4f89-11d3-9a0c-0305e82c3301";
  private const string OtherAccountId = "6ba7b810-9dad-11d1-80b4-00c04fd430c8";
  private const string AssetId = "9b2d3c4e-1a2b-4c5d-8e9f-0a1b2c3d4e5f";
  private const string OtherAssetId = "7c9e6679-7425-40de-944b-e07fc1f90ae7";
  private const string LotA = "0f8fad5b-d9cb-469f-a165-70867728950e";
  private const string LotB = "16fd2706-8baf-433b-82eb-8c7fada847da";
  private const string CategoryId = "a8098c1a-f86e-11da-bd1a-00112444be1e";
  private const string SaleId = "c9bf9e57-1685-4c89-bafb-ff5af830be8a";

  private readonly FakeTivApiClient _api = new();

  private HoldingSaleTools Tools => new(_api);

  private static JsonElement Body(string json) => JsonDocument.Parse(json).RootElement;

  private static SaleLot[] TwoLots => [new SaleLot { HoldingId = LotA, Quantity = 1.5m }, new SaleLot { HoldingId = LotB, Quantity = 0.5m }];

  // ---- Lookups ----

  [Fact]
  public async Task The_lookups_are_single_reads()
  {
    await Tools.ListHoldingSaleCategories($" {AccountId} ");
    await Tools.ListHoldingTransferTargets();

    Assert.Equal("tracking/holdings/sales/categories", _api.Calls[0].Path);
    Assert.Equal(AccountId, _api.Calls[0].Query!["accountId"]);
    Assert.Equal("tracking/holdings/transfers/targets", _api.Calls[1].Path);
    await Assert.ThrowsAsync<McpException>(() => Tools.ListHoldingSaleCategories("not-an-id"));
  }

  // ---- A sale ----

  [Fact]
  public async Task SellHolding_sends_the_sale_with_the_total_quantity_worked_out_from_its_lots()
  {
    var lots = new[]
    {
      new SaleLot
      {
        HoldingId = LotA,
        Quantity = 1.5m,
        CategoryId = CategoryId,
      },
      new SaleLot { HoldingId = LotB, Quantity = 0.5m },
    };

    await Tools.SellHolding(AccountId, AssetId, "2026-12-20", 95000m, 189500m, lots, fee: 500m, note: " Rebalancing ");

    var sent = Assert.Single(_api.Posts);
    Assert.Equal("tracking/holdings/sales/execute", sent.Path);
    var body = Body(sent.Body);
    Assert.Equal(AccountId, body.GetProperty("accountId").GetString());
    Assert.Equal(AssetId, body.GetProperty("assetDefinitionId").GetString());
    Assert.Equal("2026-12-20", body.GetProperty("saleDate").GetString());
    Assert.Equal(2.0m, body.GetProperty("totalQuantity").GetDecimal());
    Assert.Equal(95000m, body.GetProperty("pricePerUnit").GetDecimal());
    Assert.Equal(189500m, body.GetProperty("netProceeds").GetDecimal());
    Assert.Equal(500m, body.GetProperty("fee").GetDecimal());
    Assert.Equal("Rebalancing", body.GetProperty("note").GetString());
    Assert.Equal(JsonValueKind.Null, body.GetProperty("categoryId").ValueKind);
    var allocations = body.GetProperty("allocations");
    Assert.Equal(2, allocations.GetArrayLength());
    Assert.Equal(LotA, allocations[0].GetProperty("holdingId").GetString());
    Assert.Equal(1.5m, allocations[0].GetProperty("quantity").GetDecimal());
    Assert.Equal(CategoryId, allocations[0].GetProperty("categoryId").GetString());
    Assert.Equal(JsonValueKind.Null, allocations[1].GetProperty("categoryId").ValueKind);
  }

  [Fact]
  public async Task PreviewHoldingSale_sends_the_same_sale_to_the_preview_and_records_nothing()
  {
    await Tools.PreviewHoldingSale(AccountId, AssetId, "2026-12-20", 95000m, 189500m, TwoLots, categoryId: CategoryId);
    var preview = Assert.Single(_api.Posts);
    await Tools.SellHolding(AccountId, AssetId, "2026-12-20", 95000m, 189500m, TwoLots, categoryId: CategoryId);

    Assert.Equal("tracking/holdings/sales/preview", preview.Path);
    Assert.Equal(preview.Body, _api.Posts[1].Body);
    Assert.Equal(0m, Body(preview.Body).GetProperty("fee").GetDecimal());
    Assert.Equal(CategoryId, Body(preview.Body).GetProperty("categoryId").GetString());
  }

  [Fact]
  public async Task A_sale_checks_its_amounts_and_lots_before_anything_is_sent()
  {
    Task Sell(decimal price = 95000m, decimal net = 1000m, SaleLot[]? lots = null, decimal? fee = null, string date = "2026-12-20") =>
      Tools.SellHolding(AccountId, AssetId, date, price, net, lots ?? TwoLots, fee);

    var noPrice = await Assert.ThrowsAsync<McpException>(() => Sell(price: 0m));
    var negativeNet = await Assert.ThrowsAsync<McpException>(() => Sell(net: -1m));
    var negativeFee = await Assert.ThrowsAsync<McpException>(() => Sell(fee: -0.01m));
    var badDate = await Assert.ThrowsAsync<McpException>(() => Sell(date: "12/20/2026"));
    var noLots = await Assert.ThrowsAsync<McpException>(() => Sell(lots: []));
    var zeroLot = await Assert.ThrowsAsync<McpException>(() => Sell(lots: [new SaleLot { HoldingId = LotA, Quantity = 0m }]));
    var badLot = await Assert.ThrowsAsync<McpException>(() => Sell(lots: [new SaleLot { HoldingId = "lot-1", Quantity = 1m }]));
    var twice = await Assert.ThrowsAsync<McpException>(() => Sell(lots: [new SaleLot { HoldingId = LotA, Quantity = 1m }, new SaleLot { HoldingId = LotA.ToUpperInvariant(), Quantity = 1m }]));
    var tooMany = await Assert.ThrowsAsync<McpException>(() => Sell(lots: Enumerable.Range(0, 51).Select(_ => new SaleLot { HoldingId = Guid.NewGuid().ToString(), Quantity = 1m }).ToArray()));

    Assert.Equal("pricePerUnit must be more than zero.", noPrice.Message);
    Assert.StartsWith("netProceeds must be zero or more", negativeNet.Message);
    Assert.Equal("fee must be zero or more.", negativeFee.Message);
    Assert.StartsWith("saleDate must be a date written as YYYY-MM-DD", badDate.Message);
    Assert.StartsWith("lots must name at least one lot", noLots.Message);
    Assert.Equal("lots entry 1 quantity must be more than zero.", zeroLot.Message);
    Assert.StartsWith("lots entry 1 holdingId", badLot.Message);
    Assert.StartsWith("lots entry 2 names a lot that is already in the list.", twice.Message);
    Assert.Equal("lots can name at most 50 lots in one call.", tooMany.Message);
    Assert.Empty(_api.Posts);
  }

  // ---- A swap ----

  [Fact]
  public async Task SwapHoldings_sends_both_sides_as_one_swap()
  {
    await Tools.SwapHoldings(AccountId, AssetId, OtherAssetId, "2026-12-21", 190000m, 48.25m, TwoLots, fee: 120m, keepLotLabelsApart: true, note: "BTC to ETH");

    var sent = Assert.Single(_api.Posts);
    Assert.Equal("tracking/holdings/swaps/execute", sent.Path);
    var body = Body(sent.Body);
    Assert.Equal(AssetId, body.GetProperty("sourceAssetDefinitionId").GetString());
    Assert.Equal(OtherAssetId, body.GetProperty("destinationAssetDefinitionId").GetString());
    Assert.Equal("2026-12-21", body.GetProperty("saleDate").GetString());
    Assert.Equal(2.0m, body.GetProperty("sourceQuantity").GetDecimal());
    Assert.Equal(190000m, body.GetProperty("swapValue").GetDecimal());
    Assert.Equal(48.25m, body.GetProperty("destinationQuantity").GetDecimal());
    Assert.Equal(120m, body.GetProperty("fee").GetDecimal());
    Assert.True(body.GetProperty("maintainLotLabelSeparation").GetBoolean());
    Assert.Equal(2, body.GetProperty("allocations").GetArrayLength());
  }

  [Fact]
  public async Task A_swap_checks_its_arguments_before_anything_is_sent()
  {
    var same = await Assert.ThrowsAsync<McpException>(() => Tools.SwapHoldings(AccountId, AssetId, AssetId.ToUpperInvariant(), "2026-12-21", 100m, 1m, TwoLots));
    var noValue = await Assert.ThrowsAsync<McpException>(() => Tools.SwapHoldings(AccountId, AssetId, OtherAssetId, "2026-12-21", 0m, 1m, TwoLots));
    var nothingReceived = await Assert.ThrowsAsync<McpException>(() => Tools.SwapHoldings(AccountId, AssetId, OtherAssetId, "2026-12-21", 100m, 0m, TwoLots));
    var perLotCategory = await Assert.ThrowsAsync<McpException>(
      () =>
        Tools.SwapHoldings(
          AccountId,
          AssetId,
          OtherAssetId,
          "2026-12-21",
          100m,
          1m,
          [
            new SaleLot
            {
              HoldingId = LotA,
              Quantity = 1m,
              CategoryId = CategoryId,
            },
          ]
        )
    );

    Assert.StartsWith("The two assets are the same.", same.Message);
    Assert.Equal("swapValue must be more than zero.", noValue.Message);
    Assert.Equal("destinationQuantity must be more than zero.", nothingReceived.Message);
    Assert.StartsWith("lots entry 1 categoryId is only for a sale", perLotCategory.Message);
    Assert.Empty(_api.Posts);
  }

  // ---- A transfer ----

  [Theory]
  [InlineData("labelChange", 0)]
  [InlineData("Contribution", 1)]
  [InlineData("taxableownershipchange", 2)]
  public async Task TransferHolding_sends_the_treatment_as_the_apis_number(string treatment, int number)
  {
    await Tools.TransferHolding(AccountId, AssetId, "2026-12-22", treatment, stays: true, TwoLots, destinationLotLabel: " Jane ");

    var body = Body(Assert.Single(_api.Posts).Body);
    Assert.Equal(number, body.GetProperty("treatment").GetInt32());
    Assert.True(body.GetProperty("internal").GetBoolean());
    Assert.Equal("Jane", body.GetProperty("destinationLotLabel").GetString());
    Assert.Equal(2.0m, body.GetProperty("totalQuantity").GetDecimal());
    Assert.Equal(0m, body.GetProperty("fmvPerUnit").GetDecimal());
    Assert.Equal("2026-12-22", body.GetProperty("transferDate").GetString());
  }

  [Fact]
  public async Task TransferHolding_can_move_lots_to_another_account_or_out_for_good()
  {
    await Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "contribution", stays: true, TwoLots, fairMarketValuePerUnit: 94000m, destinationAccountId: OtherAccountId);
    await Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "taxableOwnershipChange", stays: false, TwoLots, note: "Gift");

    Assert.All(_api.Posts, post => Assert.Equal("tracking/holdings/transfers/execute", post.Path));
    var moved = Body(_api.Posts[0].Body);
    Assert.Equal(OtherAccountId, moved.GetProperty("destinationAccountId").GetString());
    Assert.Equal(94000m, moved.GetProperty("fmvPerUnit").GetDecimal());
    var gone = Body(_api.Posts[1].Body);
    Assert.False(gone.GetProperty("internal").GetBoolean());
    Assert.Equal(JsonValueKind.Null, gone.GetProperty("destinationAccountId").ValueKind);
    Assert.Equal("Gift", gone.GetProperty("note").GetString());
  }

  [Fact]
  public async Task A_transfer_refuses_choices_that_contradict_each_other_before_anything_is_sent()
  {
    var unknown = await Assert.ThrowsAsync<McpException>(() => Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "gift", true, TwoLots));
    var leavesWithDestination = await Assert.ThrowsAsync<McpException>(
      () => Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "contribution", stays: false, TwoLots, destinationAccountId: OtherAccountId)
    );
    var labelThatLeaves = await Assert.ThrowsAsync<McpException>(() => Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "labelChange", stays: false, TwoLots));
    var labelThatMoves = await Assert.ThrowsAsync<McpException>(
      () => Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "labelChange", stays: true, TwoLots, destinationAccountId: OtherAccountId)
    );
    var mergeElsewhere = await Assert.ThrowsAsync<McpException>(() => Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "contribution", true, TwoLots, mergeSplitLots: true));
    var negativeValue = await Assert.ThrowsAsync<McpException>(() => Tools.TransferHolding(AccountId, AssetId, "2026-12-22", "contribution", true, TwoLots, fairMarketValuePerUnit: -1m));

    Assert.StartsWith("treatment must be one of: labelChange, contribution, taxableOwnershipChange", unknown.Message);
    Assert.StartsWith("destinationAccountId is only for lots that stay", leavesWithDestination.Message);
    Assert.StartsWith("'labelChange' renames the label of lots that stay in the same account.", labelThatLeaves.Message);
    Assert.StartsWith("'labelChange' renames the label of lots that stay in the same account.", labelThatMoves.Message);
    Assert.Equal("mergeSplitLots is only for 'labelChange'.", mergeElsewhere.Message);
    Assert.Equal("fairMarketValuePerUnit must be zero or more.", negativeValue.Message);
    Assert.Empty(_api.Posts);
  }

  // ---- Undoing ----

  [Fact]
  public async Task ReverseHoldingSale_undoes_a_sale_by_its_id_and_an_in_place_transfer_by_its_event_group()
  {
    await Tools.ReverseHoldingSale(saleId: $" {SaleId} ");
    await Tools.ReverseHoldingSale(eventGroupId: SaleId);

    Assert.Equal($"tracking/holdings/sales/{SaleId}", Assert.Single(_api.Deletes).Path);
    Assert.Equal($"tracking/holdings/journal/{SaleId}/reverse", Assert.Single(_api.Posts).Path);
  }

  [Fact]
  public async Task ReverseHoldingSale_needs_one_id_and_not_both()
  {
    var neither = await Assert.ThrowsAsync<McpException>(() => Tools.ReverseHoldingSale());
    var both = await Assert.ThrowsAsync<McpException>(() => Tools.ReverseHoldingSale(SaleId, LotA));

    Assert.Equal("Give either saleId or eventGroupId, one and not both.", neither.Message);
    Assert.Equal(neither.Message, both.Message);
    Assert.Empty(_api.Deletes);
    Assert.Empty(_api.Posts);
  }
}
