using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Models;
using tivMcp.Api.Services;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Tools that dispose of the signed-in user's holdings: sell lots for cash, swap one asset for
/// another, and transfer lots to another owner, account or label. Each one checks its arguments,
/// sends a single request to the trackItsValue API and returns what the API answered. The API
/// works out the cost basis, the gain or loss and its term, writes the tax events and applies its
/// own rules (the asset tracking level, whose account it is, what a lot has left); none of that is
/// worked out here. Every one of these can be undone with reverse_holding_sale.
/// </summary>
[McpServerToolType]
public sealed class HoldingSaleTools
{
  private const string LevelNote = " Holdings unlock at a higher user level; if the user has not reached it, the call is refused with the reason.";
  private const string LotsHint = "The lots it comes from, at least 1 and at most 50: read them with list_open_lots and say how much is taken from each.";
  private const string TaxNote = " This has tax consequences and writes them to the user's records: show the user what will be recorded and get their yes first.";

  private static readonly string[] Treatments = ["labelChange", "contribution", "taxableOwnershipChange"];

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public HoldingSaleTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// GET tracking/holdings/sales/categories?accountId=
  /// </summary>
  [McpServerTool(Name = "list_holding_sale_categories", Title = "List Holding Sale Categories", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List the categories of one of the signed-in user's accounts that the cash from a sale can be put into, with the one used when none is named." + LevelNote)]
  public Task<string> ListHoldingSaleCategories(
    [Description("The account's id, as list_accounts or get_holdings_overview returned it.")] string accountId,
    CancellationToken cancellationToken = default
  )
  {
    var query = new Dictionary<string, string> { ["accountId"] = ToolArguments.RequireId(nameof(accountId), accountId) };

    return _tivApi.GetJsonAsync("tracking/holdings/sales/categories", query, cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/transfers/targets
  /// </summary>
  [McpServerTool(Name = "list_holding_transfer_targets", Title = "List Holding Transfer Targets", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List the signed-in user's accounts a holding can be transferred into, each with its categories. Use it before transfer_holding when lots move to another account." + LevelNote)]
  public Task<string> ListHoldingTransferTargets(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("tracking/holdings/transfers/targets", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// POST tracking/holdings/sales/preview
  /// </summary>
  [McpServerTool(Name = "preview_holding_sale", Title = "Preview Holding Sale", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Work out what a sale would record, without recording anything: for each lot the cost basis, the gain or loss and whether it is short or long term, and the totals. "
      + "It also says when the lots or amounts are not valid. Call it before sell_holding and show the user the result. The arguments are the same as sell_holding's."
      + LevelNote
  )]
  public Task<string> PreviewHoldingSale(
    [Description("The account the asset is held in, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("The asset's assetDefinitionId, as a holdings tool returned it.")] string assetDefinitionId,
    [Description("The day of the sale, written as YYYY-MM-DD.")] string saleDate,
    [Description("The market price per unit at the sale. More than zero.")] decimal pricePerUnit,
    [Description("The cash the seller received in total, after fees. Zero or more.")] decimal netProceeds,
    [Description(LotsHint)] SaleLot[] lots,
    [Description("The fee as stated on the confirmation. Zero or more. Leave empty for 0.")] decimal? fee = null,
    [Description("The account category the cash goes into, as list_holding_sale_categories returned it. Leave empty for the account's usual one.")] string? categoryId = null,
    [Description("A note kept with the sale. Optional.")] string? note = null,
    CancellationToken cancellationToken = default
  )
  {
    return _tivApi.PostJsonAsync("tracking/holdings/sales/preview", SaleBody(accountId, assetDefinitionId, saleDate, pricePerUnit, netProceeds, lots, fee, categoryId, note), cancellationToken);
  }

  /// <summary>
  /// POST tracking/holdings/sales/execute
  /// </summary>
  [McpServerTool(Name = "sell_holding", Title = "Sell Holding", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
  [Description(
    "Record the sale of an asset for cash: the lots sold are reduced, the gain or loss is realised and written to the tax records, and the cash is deposited in the account. "
      + "Say which lots the sale comes from and how much from each; that choice decides the cost basis and whether a gain is short or long term. "
      + "Call preview_holding_sale with the same arguments first. The answer gives the saleId, which reverse_holding_sale takes to undo it. "
      + "Calling this twice records two sales; after a failure check list_holding_sales before trying again."
      + TaxNote
      + LevelNote
  )]
  public async Task<string> SellHolding(
    [Description("The account the asset is held in, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("The asset's assetDefinitionId, as a holdings tool returned it.")] string assetDefinitionId,
    [Description("The day of the sale, written as YYYY-MM-DD.")] string saleDate,
    [Description("The market price per unit at the sale. More than zero.")] decimal pricePerUnit,
    [Description("The cash the seller received in total, after fees. Zero or more.")] decimal netProceeds,
    [Description(LotsHint)] SaleLot[] lots,
    [Description("The fee as stated on the confirmation. Zero or more. Leave empty for 0.")] decimal? fee = null,
    [Description("The account category the cash goes into, as list_holding_sale_categories returned it. Leave empty for the account's usual one.")] string? categoryId = null,
    [Description("A note kept with the sale. Optional.")] string? note = null,
    CancellationToken cancellationToken = default
  )
  {
    var body = SaleBody(accountId, assetDefinitionId, saleDate, pricePerUnit, netProceeds, lots, fee, categoryId, note);

    return await ExecuteAsync("tracking/holdings/sales/execute", body, "Recording the sale failed.", "sale", cancellationToken);
  }

  /// <summary>
  /// POST tracking/holdings/swaps/execute
  /// </summary>
  [McpServerTool(Name = "swap_holdings", Title = "Swap Holdings", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
  [Description(
    "Record a swap of one asset for another in the same account, such as one cryptocurrency traded for another: the source lots are sold at the swap's value and the destination asset is bought with the proceeds, on the same day, as one record. "
      + "The gain or loss on the source is realised and written to the tax records. Take both assetDefinitionIds from the holdings tools, search_assets or lookup_asset. "
      + "The answer gives the saleId, which reverse_holding_sale takes to undo both sides. Calling this twice records two swaps; after a failure check list_holding_sales before trying again."
      + TaxNote
      + LevelNote
  )]
  public async Task<string> SwapHoldings(
    [Description("The account both assets are held in, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("The assetDefinitionId of the asset given up.")] string sourceAssetDefinitionId,
    [Description("The assetDefinitionId of the asset received.")] string destinationAssetDefinitionId,
    [Description("The day of the swap, written as YYYY-MM-DD.")] string swapDate,
    [Description("What the swap was worth in total in the account's currency, before the fee. More than zero.")] decimal swapValue,
    [Description("How many units of the destination asset were received. More than zero.")] decimal destinationQuantity,
    [Description("The source lots given up. " + LotsHint)] SaleLot[] lots,
    [Description("The fee in the account's currency. Zero or more. Leave empty for 0.")] decimal? fee = null,
    [Description("True to keep the destination in separate lots, one for each label the source lots carried. False (the default) makes one destination lot.")] bool keepLotLabelsApart = false,
    [Description("The account category the swap's cash passes through. Leave empty for the account's usual one.")] string? categoryId = null,
    [Description("A note kept with the swap. Optional.")] string? note = null,
    CancellationToken cancellationToken = default
  )
  {
    var source = ToolArguments.RequireId(nameof(sourceAssetDefinitionId), sourceAssetDefinitionId);
    var destination = ToolArguments.RequireId(nameof(destinationAssetDefinitionId), destinationAssetDefinitionId);
    if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
    {
      throw new McpException("The two assets are the same. A swap gives up one asset for a different one.");
    }
    RequireMoreThanZero(nameof(swapValue), swapValue);
    RequireMoreThanZero(nameof(destinationQuantity), destinationQuantity);
    var allocations = Allocations(lots, withCategories: false);
    var body = new
    {
      accountId = ToolArguments.RequireId(nameof(accountId), accountId),
      sourceAssetDefinitionId = source,
      saleDate = ToolArguments.RequireDate(nameof(swapDate), swapDate),
      sourceQuantity = allocations.Sum(lot => lot.quantity),
      swapValue,
      fee = ZeroOrMore(nameof(fee), fee),
      note = ToolArguments.OptionalText(nameof(note), note),
      destinationAssetDefinitionId = destination,
      destinationQuantity,
      maintainLotLabelSeparation = keepLotLabelsApart,
      categoryId = ToolArguments.OptionalId(nameof(categoryId), categoryId),
      allocations,
    };

    return await ExecuteAsync("tracking/holdings/swaps/execute", JsonSerializer.Serialize(body), "Recording the swap failed.", "swap", cancellationToken);
  }

  /// <summary>
  /// POST tracking/holdings/transfers/execute
  /// </summary>
  [McpServerTool(Name = "transfer_holding", Title = "Transfer Holding", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
  [Description(
    "Record a transfer of lots: a change of owner, account or label, not a sale for cash. treatment says how it is taxed and must be the user's own choice, never a guess: "
      + "'labelChange' only renames the lot label on whole lots in the same account (no tax, nothing else changes); "
      + "'contribution' moves lots without tax, carrying over their cost basis and purchase date, and records the fair market value for the audit trail (a capital contribution to a company, or a move to another account); "
      + "'taxableOwnershipChange' treats the lots as sold at fair market value: the gain is realised and written to the tax records, and when the lots stay with the user a new lot starts at that value with a new holding period. "
      + "Set stays to true when the lots remain among the user's holdings (another account, or another label), false when they leave for good, such as a gift. "
      + "The answer gives a saleId, or an eventGroupId for a change made in place; reverse_holding_sale takes either to undo it. "
      + "Calling this twice records two transfers; after a failure check get_account_holdings_journal and list_holding_sales before trying again."
      + TaxNote
      + LevelNote
  )]
  public async Task<string> TransferHolding(
    [Description("The account the lots are in now, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("The asset's assetDefinitionId, as a holdings tool returned it.")] string assetDefinitionId,
    [Description("The day of the transfer, written as YYYY-MM-DD.")] string transferDate,
    [Description("'labelChange', 'contribution' or 'taxableOwnershipChange'. Ask the user; it decides the tax.")] string treatment,
    [Description("True when the lots stay among the user's holdings, false when they leave for good.")] bool stays,
    [Description("The lots transferred. " + LotsHint)] SaleLot[] lots,
    [Description("The fair market value per unit on the transfer date. Leave empty to use the latest known price.")] decimal? fairMarketValuePerUnit = null,
    [Description("The account the lots move into, as list_holding_transfer_targets returned it. Only when stays is true; leave empty for the same account.")] string? destinationAccountId = null,
    [Description("The lot label the moved lots carry afterwards, for example the new owner. Leave empty for none.")] string? destinationLotLabel = null,
    [Description("For 'labelChange' only: true to merge lots that were split from one purchase and now share a label back into one lot.")] bool mergeSplitLots = false,
    [Description("A note kept with the transfer. Optional.")] string? note = null,
    CancellationToken cancellationToken = default
  )
  {
    var how = ToolArguments.RequireOneOf(nameof(treatment), treatment, Treatments);
    var destination = ToolArguments.OptionalId(nameof(destinationAccountId), destinationAccountId);
    if (!stays && destination != null)
    {
      throw new McpException("destinationAccountId is only for lots that stay among the user's holdings. Set stays to true, or leave it empty.");
    }
    if (how == "labelChange" && (!stays || destination != null))
    {
      throw new McpException("'labelChange' renames the label of lots that stay in the same account. For lots that move or leave, use 'contribution' or 'taxableOwnershipChange'.");
    }
    if (mergeSplitLots && how != "labelChange")
    {
      throw new McpException("mergeSplitLots is only for 'labelChange'.");
    }
    if (fairMarketValuePerUnit is < 0)
    {
      throw new McpException("fairMarketValuePerUnit must be zero or more.");
    }
    var allocations = Allocations(lots, withCategories: false);
    var body = new
    {
      accountId = ToolArguments.RequireId(nameof(accountId), accountId),
      assetDefinitionId = ToolArguments.RequireId(nameof(assetDefinitionId), assetDefinitionId),
      transferDate = ToolArguments.RequireDate(nameof(transferDate), transferDate),
      totalQuantity = allocations.Sum(lot => lot.quantity),
      fmvPerUnit = fairMarketValuePerUnit ?? 0m,
      note = ToolArguments.OptionalText(nameof(note), note),
      // The API's TaxTreatment enum, sent as its number.
      treatment = Array.IndexOf(Treatments, how),
      @internal = stays,
      destinationAccountId = destination,
      destinationLotLabel = ToolArguments.OptionalText(nameof(destinationLotLabel), destinationLotLabel),
      consolidateGroups = mergeSplitLots,
      allocations,
    };

    return await ExecuteAsync("tracking/holdings/transfers/execute", JsonSerializer.Serialize(body), "Recording the transfer failed.", "transfer", cancellationToken);
  }

  /// <summary>
  /// DELETE tracking/holdings/sales/{saleId} or POST tracking/holdings/journal/{eventGroupId}/reverse
  /// </summary>
  [McpServerTool(Name = "reverse_holding_sale", Title = "Reverse Holding Sale, Swap or Transfer", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
  [Description(
    "Undo a recorded sale, swap or transfer: the lots get back what was taken from them, the cash deposit and the tax events it wrote are removed, and for a swap the destination lot is removed too. "
      + "Give the saleId that sell_holding, swap_holdings, transfer_holding or list_holding_sales returned. For a transfer that was made in place (its answer gave an eventGroupId and no saleId), give that eventGroupId instead. "
      + "It is refused, with the reason, when something recorded later depends on it. Confirm with the user first."
      + LevelNote
  )]
  public async Task<string> ReverseHoldingSale(
    [Description("The saleId of the sale, swap or transfer to undo. Leave empty when giving eventGroupId.")] string? saleId = null,
    [Description("The eventGroupId of a transfer made in place. Leave empty when giving saleId.")] string? eventGroupId = null,
    CancellationToken cancellationToken = default
  )
  {
    var sale = ToolArguments.OptionalId(nameof(saleId), saleId);
    var group = ToolArguments.OptionalId(nameof(eventGroupId), eventGroupId);
    if ((sale == null) == (group == null))
    {
      throw new McpException("Give either saleId or eventGroupId, one and not both.");
    }

    try
    {
      return sale != null
        ? await _tivApi.DeleteJsonAsync($"tracking/holdings/sales/{sale}", "{}", cancellationToken)
        : await _tivApi.PostJsonAsync($"tracking/holdings/journal/{group}/reverse", "{}", cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Undoing it failed.",
        failure.OutcomeUnknown ? "It may or may not have been undone. Check list_holding_sales and get_account_holdings before trying again." : "Nothing was changed."
      );
    }
  }

  private async Task<string> ExecuteAsync(string path, string body, string what, string kind, CancellationToken cancellationToken)
  {
    try
    {
      return await _tivApi.PostJsonAsync(path, body, cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        what,
        failure.OutcomeUnknown ? $"The {kind} may or may not have been recorded. Check list_holding_sales before trying again, so it is not recorded twice." : "Nothing was recorded."
      );
    }
  }

  private static string SaleBody(string accountId, string assetDefinitionId, string saleDate, decimal pricePerUnit, decimal netProceeds, SaleLot[] lots, decimal? fee, string? categoryId, string? note)
  {
    RequireMoreThanZero(nameof(pricePerUnit), pricePerUnit);
    if (netProceeds < 0)
    {
      throw new McpException("netProceeds must be zero or more: the cash received after fees.");
    }
    var allocations = Allocations(lots, withCategories: true);
    var body = new
    {
      accountId = ToolArguments.RequireId(nameof(accountId), accountId),
      assetDefinitionId = ToolArguments.RequireId(nameof(assetDefinitionId), assetDefinitionId),
      saleDate = ToolArguments.RequireDate(nameof(saleDate), saleDate),
      totalQuantity = allocations.Sum(lot => lot.quantity),
      pricePerUnit,
      netProceeds,
      fee = ZeroOrMore(nameof(fee), fee),
      note = ToolArguments.OptionalText(nameof(note), note),
      categoryId = ToolArguments.OptionalId(nameof(categoryId), categoryId),
      allocations,
    };
    return JsonSerializer.Serialize(body);
  }

  // The lots as the API takes them. The total quantity sent with them is their sum, so the two
  // can never disagree.
  private static List<(string holdingId, decimal quantity, string? categoryId)> AllocationsOf(SaleLot[]? lots, bool withCategories)
  {
    if (lots == null || lots.Length == 0)
    {
      throw new McpException("lots must name at least one lot: read them with list_open_lots and say how much comes from each.");
    }
    if (lots.Length > 50)
    {
      throw new McpException("lots can name at most 50 lots in one call.");
    }
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var result = new List<(string, decimal, string?)>();
    for (var index = 0; index < lots.Length; index++)
    {
      var entry = $"lots entry {index + 1}";
      var lot = lots[index] ?? throw new McpException($"{entry} is empty.");
      var holding = ToolArguments.RequireId($"{entry} holdingId", lot.HoldingId);
      if (lot.Quantity <= 0)
      {
        throw new McpException($"{entry} quantity must be more than zero.");
      }
      if (!seen.Add(holding))
      {
        throw new McpException($"{entry} names a lot that is already in the list. Give each lot once, with the whole quantity taken from it.");
      }
      var category = ToolArguments.OptionalId($"{entry} categoryId", lot.CategoryId);
      if (category != null && !withCategories)
      {
        throw new McpException($"{entry} categoryId is only for a sale: a swap or a transfer deposits no cash per lot.");
      }
      result.Add((holding, lot.Quantity, category));
    }
    return result;
  }

  private static List<AllocationBody> Allocations(SaleLot[]? lots, bool withCategories)
  {
    return AllocationsOf(lots, withCategories).Select(lot => new AllocationBody(lot.holdingId, lot.quantity, lot.categoryId)).ToList();
  }

  private static void RequireMoreThanZero(string name, decimal value)
  {
    if (value <= 0)
    {
      throw new McpException($"{name} must be more than zero.");
    }
  }

  private static decimal ZeroOrMore(string name, decimal? value)
  {
    if (value is < 0)
    {
      throw new McpException($"{name} must be zero or more.");
    }
    return value ?? 0m;
  }

#pragma warning disable IDE1006 // The names are the API's JSON names.
  private sealed record AllocationBody(string holdingId, decimal quantity, string? categoryId);
#pragma warning restore IDE1006
}
