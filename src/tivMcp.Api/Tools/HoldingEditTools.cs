using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Tools that change the signed-in user's holdings: add a purchase lot, correct one, remove one,
/// and make an asset known so it can be held. Each one checks its arguments, sends a single
/// request to the trackItsValue API and returns what the API answered; the API applies its own
/// rules (the asset tracking level, whose account it is, a lot with recorded sales). Selling,
/// swapping and transferring holdings are not offered here: they have tax consequences the
/// website walks the user through.
/// </summary>
[McpServerToolType]
public sealed class HoldingEditTools
{
  private const string LevelNote = " Holdings unlock at a higher user level; if the user has not reached it, the call is refused with the reason.";

  private static readonly string[] Origins = ["bought", "converted", "transfer", "mined", "staking", "airdrop", "reward", "gift", "inherited"];

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public HoldingEditTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// POST tracking/assets/definitions/lookup
  /// </summary>
  [McpServerTool(Name = "lookup_asset", Title = "Look Up Asset", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = true)]
  [Description(
    "Make an asset known to trackItsValue by its ticker symbol, for example 'MU' or 'BTC', and get its assetDefinitionId, which add_holding needs. "
      + "If trackItsValue already knows the symbol this only returns it; otherwise it is looked up at the price service and added, with its price history. "
      + "Try search_assets first: it changes nothing. A symbol the price service does not know is refused."
      + LevelNote
  )]
  public Task<string> LookupAsset(
    [Description("The ticker symbol, for example 'MU'.")] string symbol,
    [Description("The class of asset, an id from list_asset_classes, when the same symbol exists in more than one. Leave empty otherwise.")] int? assetClassId = null,
    CancellationToken cancellationToken = default
  )
  {
    var ticker = ToolArguments.RequireText(nameof(symbol), symbol).ToUpperInvariant();
    if (ticker.Length > 20 || ticker.Any(char.IsWhiteSpace))
    {
      throw new McpException("symbol must be one ticker symbol of at most 20 characters, without spaces.");
    }
    if (assetClassId != null)
    {
      ToolArguments.RequireRange(nameof(assetClassId), assetClassId.Value, 1, 1000);
    }

    return _tivApi.PostJsonAsync("tracking/assets/definitions/lookup", JsonSerializer.Serialize(new { symbol = ticker, assetClassId }), cancellationToken);
  }

  /// <summary>
  /// POST tracking/holdings
  /// </summary>
  [McpServerTool(Name = "add_holding", Title = "Add Holding", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
  [Description(
    "Add a holding to one of the signed-in user's accounts: one purchase lot of an asset, with how much of it and what the whole lot cost. "
      + "Take accountId from list_accounts and assetDefinitionId from search_assets or lookup_asset. "
      + "Leave accountId empty to add a watched asset instead: one the user does not own and only wants to follow. "
      + "Set recordWithdrawal to true when the purchase was paid from the account's cash and that payment is not in the account yet: a withdrawal of the cost is then recorded with it. "
      + "Calling this twice adds two lots; check get_account_holdings before trying again after a failure."
      + LevelNote
  )]
  public Task<string> AddHolding(
    [Description("The asset's assetDefinitionId, as search_assets or lookup_asset returned it.")] string assetDefinitionId,
    [Description("How many units were bought, for example 200 shares or 0.5 coins. More than zero.")] decimal quantity,
    [Description("What the whole lot cost in total, fees included, as a positive number; 0 if it cost nothing (a gift, an airdrop).")] decimal costBasis,
    [Description("The account that holds it, as list_accounts returned it. Leave empty for a watched asset.")] string? accountId = null,
    [Description("The day it was bought, written as YYYY-MM-DD. Leave empty for today.")] string? purchaseDate = null,
    [Description("The price paid per unit. Leave empty to have it worked out from the cost and the quantity.")] decimal? purchasePrice = null,
    [Description("How the user came to hold it: bought (the default), converted, transfer, mined, staking, airdrop, reward, gift or inherited. It decides how a later sale is taxed.")]
      string? origin = null,
    [Description("A label for the lot, for example where it is kept. Optional.")] string? lotLabel = null,
    [Description("A note. Optional.")] string? notes = null,
    [Description("True to also record the cost as a withdrawal from the account's cash. Only for a bought lot in an account.")] bool recordWithdrawal = false,
    CancellationToken cancellationToken = default
  )
  {
    var asset = ToolArguments.RequireId(nameof(assetDefinitionId), assetDefinitionId);
    var account = ToolArguments.OptionalId(nameof(accountId), accountId);
    RequireAmounts(quantity, costBasis, purchasePrice);
    if (recordWithdrawal && account == null)
    {
      throw new McpException("recordWithdrawal needs an accountId: a watched asset is not paid for.");
    }

    var body = new
    {
      accountId = account,
      assetDefinitionId = asset,
      quantity,
      costBasis,
      notes = ToolArguments.OptionalText(nameof(notes), notes),
      createOffsetActual = recordWithdrawal,
      purchaseDate = ToolArguments.OptionalDate(nameof(purchaseDate), purchaseDate),
      purchasePrice,
      lotLabel = ToolArguments.OptionalText(nameof(lotLabel), lotLabel),
      origin = OptionalOrigin(origin),
    };
    return _tivApi.PostJsonAsync("tracking/holdings", JsonSerializer.Serialize(body), cancellationToken);
  }

  /// <summary>
  /// PUT tracking/holdings/{holdingId}
  /// </summary>
  [McpServerTool(Name = "update_holding", Title = "Update Holding", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    "Correct one holding (one purchase lot): its quantity, total cost, purchase date and price, how it was acquired, label and notes. "
      + "Every one of these is replaced by what is given, and anything left empty is cleared, so read the lot with get_holding first and give back the values that stay as they are. "
      + "This is for correcting what was recorded; it is not how a sale is recorded."
      + LevelNote
  )]
  public Task<string> UpdateHolding(
    [Description("The holding's id, as a holdings tool returned it.")] string holdingId,
    [Description("How many units the lot holds. More than zero.")] decimal quantity,
    [Description("What the whole lot cost in total, as a positive number or 0.")] decimal costBasis,
    [Description("The day it was bought, written as YYYY-MM-DD. Empty clears it.")] string? purchaseDate = null,
    [Description("The price paid per unit. Empty clears it.")] decimal? purchasePrice = null,
    [Description("How the user came to hold it: bought, converted, transfer, mined, staking, airdrop, reward, gift or inherited. Empty leaves it as it is.")] string? origin = null,
    [Description("A label for the lot. Empty clears it.")] string? lotLabel = null,
    [Description("A note. Empty clears it.")] string? notes = null,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(holdingId), holdingId);
    RequireAmounts(quantity, costBasis, purchasePrice);

    var body = new
    {
      quantity,
      costBasis,
      notes = ToolArguments.OptionalText(nameof(notes), notes),
      lotLabel = ToolArguments.OptionalText(nameof(lotLabel), lotLabel),
      purchaseDate = ToolArguments.OptionalDate(nameof(purchaseDate), purchaseDate),
      purchasePrice,
      origin = OptionalOrigin(origin),
    };
    return _tivApi.PutJsonAsync($"tracking/holdings/{id}", JsonSerializer.Serialize(body), cancellationToken);
  }

  /// <summary>
  /// DELETE tracking/holdings/{holdingId}
  /// </summary>
  [McpServerTool(Name = "remove_holding", Title = "Remove Holding", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
  [Description(
    "Remove one holding (one purchase lot) that was recorded by mistake, with its transactions. It cannot be undone. "
      + "A lot that has recorded sales is refused: this is not how a sale is recorded, and removing the lot would leave the sale without what was sold."
      + LevelNote
  )]
  public async Task<string> RemoveHolding([Description("The holding's id, as a holdings tool returned it.")] string holdingId, CancellationToken cancellationToken = default)
  {
    var id = ToolArguments.RequireId(nameof(holdingId), holdingId);

    await _tivApi.DeleteJsonAsync($"tracking/holdings/{id}", "{}", cancellationToken);

    // The API answers a removal with no content.
    return $"Holding {id} was removed.";
  }

  private static void RequireAmounts(decimal quantity, decimal costBasis, decimal? purchasePrice)
  {
    if (quantity <= 0)
    {
      throw new McpException("quantity must be more than zero.");
    }
    if (costBasis < 0)
    {
      throw new McpException("costBasis must be zero or more: the total the lot cost, as a positive number.");
    }
    if (purchasePrice is < 0)
    {
      throw new McpException("purchasePrice must be zero or more.");
    }
  }

  private static string? OptionalOrigin(string? origin)
  {
    return string.IsNullOrWhiteSpace(origin) ? null : ToolArguments.RequireOneOf(nameof(origin), origin, Origins);
  }
}
