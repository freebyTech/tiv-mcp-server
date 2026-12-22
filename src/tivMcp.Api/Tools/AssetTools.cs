using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Read-only tools about assets that can be held (stocks, funds, crypto and others): finding one,
/// its price history, and the detail of a single holding. Each one calls a single trackItsValue API
/// endpoint and returns its JSON unchanged. They unlock with holdings, at a higher user level.
/// </summary>
[McpServerToolType]
public sealed class AssetTools
{
  private const string LevelNote = " Holdings unlock at a higher user level; if the user has not reached it, the call is refused with the reason.";

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public AssetTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// GET tracking/assets/search?q=&amp;assetClassId=&amp;limit=
  /// </summary>
  [McpServerTool(Name = "search_assets", Title = "Search Assets", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = true)]
  [Description(
    "Find an asset by its ticker symbol or name, for example 'MU' or 'Micron': the assets trackItsValue already knows, and matches from its price service. "
      + "Use it to get the assetDefinitionId the other holdings tools take."
      + LevelNote
  )]
  public Task<string> SearchAssets(
    [Description("The ticker symbol or part of the name to look for.")] string query,
    [Description("Only assets of this class: an id from list_asset_classes. Leave empty for every class.")] int? assetClassId = null,
    [Description("How many to return at most, 1 to 25. The default is 10.")] int limit = 10,
    CancellationToken cancellationToken = default
  )
  {
    ToolArguments.RequireRange(nameof(limit), limit, 1, 25);
    var parameters = new Dictionary<string, string> { ["q"] = ToolArguments.RequireText(nameof(query), query), ["limit"] = limit.ToString(CultureInfo.InvariantCulture) };
    if (assetClassId != null)
    {
      ToolArguments.RequireRange(nameof(assetClassId), assetClassId.Value, 1, 1000);
      parameters["assetClassId"] = assetClassId.Value.ToString(CultureInfo.InvariantCulture);
    }

    return _tivApi.GetJsonAsync("tracking/assets/search", parameters, cancellationToken);
  }

  /// <summary>
  /// GET tracking/assets/classes
  /// </summary>
  [McpServerTool(Name = "list_asset_classes", Title = "List Asset Classes", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List the classes of asset trackItsValue tracks, for example stocks, funds, crypto and precious metals, each with its id." + LevelNote)]
  public Task<string> ListAssetClasses(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("tracking/assets/classes", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/assets/definitions/{assetDefinitionId}/prices?fromDate=&amp;toDate=
  /// </summary>
  [McpServerTool(Name = "get_asset_price_history", Title = "Get Asset Price History", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the daily prices trackItsValue holds for one asset between two days. "
      + "Take assetDefinitionId from a holdings tool or search_assets. Keep the range as short as the question needs: a year of daily prices is about 250 entries."
      + LevelNote
  )]
  public Task<string> GetAssetPriceHistory(
    [Description("The asset's assetDefinitionId, as a holdings tool or search_assets returned it.")] string assetDefinitionId,
    [Description("The first day, written as YYYY-MM-DD.")] string fromDate,
    [Description("The last day, written as YYYY-MM-DD. Leave empty for up to today.")] string? toDate = null,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(assetDefinitionId), assetDefinitionId);
    var from = ToolArguments.RequireDate(nameof(fromDate), fromDate);
    var to = ToolArguments.OptionalDate(nameof(toDate), toDate);
    if (to != null && string.CompareOrdinal(to, from) < 0)
    {
      throw new McpException("toDate must not be before fromDate.");
    }

    var query = new Dictionary<string, string> { ["fromDate"] = from };
    if (to != null)
    {
      query["toDate"] = to;
    }
    return _tivApi.GetJsonAsync($"tracking/assets/definitions/{id}/prices", query, cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/{holdingId}
  /// </summary>
  [McpServerTool(Name = "get_holding", Title = "Get Holding", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("Get one holding (one purchase lot) in full, with every transaction recorded against it." + LevelNote)]
  public Task<string> GetHolding([Description("The holding's id, as a holdings tool returned it.")] string holdingId, CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync($"tracking/holdings/{ToolArguments.RequireId(nameof(holdingId), holdingId)}", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/{holdingId}/journal
  /// </summary>
  [McpServerTool(Name = "get_holding_journal", Title = "Get Holding Journal", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("Get the history of non-financial events recorded for one holding, newest first: for example a transfer in kind or a change of label." + LevelNote)]
  public Task<string> GetHoldingJournal([Description("The holding's id, as a holdings tool returned it.")] string holdingId, CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync($"tracking/holdings/{ToolArguments.RequireId(nameof(holdingId), holdingId)}/journal", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/sales/lots?accountId=&amp;assetDefinitionId=&amp;price=&amp;asOf=
  /// </summary>
  [McpServerTool(Name = "list_open_lots", Title = "List Open Lots", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List the purchase lots of one asset still held in one of the signed-in user's accounts: for each lot the quantity left, what it cost, how long it has been held (short or long term) and the gain or loss it would realise if sold. "
      + "Use it for questions about unrealised gains, which lots to sell, or the tax effect of a sale. Give price to work the gains out at a price other than the latest."
      + LevelNote
  )]
  public Task<string> ListOpenLots(
    [Description("The account's id, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("The asset's assetDefinitionId, as a holdings tool or search_assets returned it.")] string assetDefinitionId,
    [Description("The price per unit to value the lots at. Leave empty for the latest price.")] decimal? price = null,
    [Description("The day a sale would happen, written as YYYY-MM-DD, which decides short or long term. Leave empty for today.")] string? asOf = null,
    CancellationToken cancellationToken = default
  )
  {
    var query = new Dictionary<string, string>
    {
      ["accountId"] = ToolArguments.RequireId(nameof(accountId), accountId),
      ["assetDefinitionId"] = ToolArguments.RequireId(nameof(assetDefinitionId), assetDefinitionId),
    };
    if (price != null)
    {
      if (price.Value <= 0)
      {
        throw new McpException("price must be greater than zero.");
      }
      query["price"] = price.Value.ToString(CultureInfo.InvariantCulture);
    }
    var day = ToolArguments.OptionalDate(nameof(asOf), asOf);
    if (day != null)
    {
      query["asOf"] = day;
    }

    return _tivApi.GetJsonAsync("tracking/holdings/sales/lots", query, cancellationToken);
  }
}
