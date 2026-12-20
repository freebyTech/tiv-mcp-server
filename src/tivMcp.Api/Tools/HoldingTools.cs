using System.ComponentModel;
using ModelContextProtocol.Server;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Read-only tools about the signed-in user's holdings: the assets (stocks, funds, crypto and
/// others) held in their accounts, what was sold, and the tax picture. Each one calls a single
/// trackItsValue API endpoint and returns its JSON unchanged. Holdings unlock at a higher user
/// level; below it the API refuses the call and says why.
/// </summary>
[McpServerToolType]
public sealed class HoldingTools
{
  private const string LevelNote = " Holdings unlock at a higher user level; if the user has not reached it, the call is refused with the reason.";

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public HoldingTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// GET tracking/holdings/overview, or GET tracking/holdings/all-as-of?date=
  /// </summary>
  [McpServerTool(Name = "get_holdings_overview", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get everything the signed-in user holds, across all of their accounts: each account with its holdings (the asset, quantity, what was paid, the current price and value, and the gain or loss), and the totals. "
      + "This is the user's investment picture; use it for questions about what they own, how a position is doing, or how concentrated they are. "
      + "Give asOfDate to value the holdings at an earlier day's prices instead of the latest."
      + LevelNote
  )]
  public Task<string> GetHoldingsOverview(
    [Description("Value the holdings as of this day, written as YYYY-MM-DD. Leave empty for the latest prices.")] string? asOfDate = null,
    CancellationToken cancellationToken = default
  )
  {
    var date = ToolArguments.OptionalDate(nameof(asOfDate), asOfDate);
    if (date == null)
    {
      return _tivApi.GetJsonAsync("tracking/holdings/overview", cancellationToken: cancellationToken);
    }

    return _tivApi.GetJsonAsync("tracking/holdings/all-as-of", new Dictionary<string, string> { ["date"] = date }, cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/all/{year}/{month}
  /// </summary>
  [McpServerTool(Name = "get_holdings_for_month", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get everything the signed-in user holds, valued for one month, with how each holding's value changed during that month. "
      + "Use it for questions about a particular month; for the current picture use get_holdings_overview."
      + LevelNote
  )]
  public Task<string> GetHoldingsForMonth(
    [Description("The four-digit year, for example 2026.")] int year,
    [Description("The month, 1 (January) to 12 (December).")] int month,
    CancellationToken cancellationToken = default
  )
  {
    ToolArguments.RequireYear(year);
    ToolArguments.RequireMonth(month);

    return _tivApi.GetJsonAsync($"tracking/holdings/all/{year}/{month}", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/account/{accountId}?year=&amp;month=
  /// </summary>
  [McpServerTool(Name = "get_account_holdings", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the holdings of one of the signed-in user's accounts, one entry per purchase lot. "
      + "Take accountId from list_accounts or get_holdings_overview. Give year and month together to value the holdings at that month's prices."
      + LevelNote
  )]
  public Task<string> GetAccountHoldings(
    [Description("The account's id, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("The four-digit year to value the holdings in. Leave empty, with month, for the latest prices.")] int? year = null,
    [Description("The month to value the holdings in, 1 to 12. Leave empty, with year, for the latest prices.")] int? month = null,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(accountId), accountId);
    if (year == null && month == null)
    {
      return _tivApi.GetJsonAsync($"tracking/holdings/account/{id}", cancellationToken: cancellationToken);
    }
    if (year == null || month == null)
    {
      throw new ModelContextProtocol.McpException("Give year and month together, or neither.");
    }
    ToolArguments.RequireYear(year.Value);
    ToolArguments.RequireMonth(month.Value);

    var query = new Dictionary<string, string>
    {
      ["year"] = year.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
      ["month"] = month.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
    return _tivApi.GetJsonAsync($"tracking/holdings/account/{id}", query, cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/watched
  /// </summary>
  [McpServerTool(Name = "list_watched_holdings", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List the assets the signed-in user is watching: positions they do not own, kept to see how a purchase would have done. "
      + "They are not part of the user's wealth; do not add them to what the user holds."
      + LevelNote
  )]
  public Task<string> ListWatchedHoldings(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("tracking/holdings/watched", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/sales?accountId=&amp;assetDefinitionId=
  /// </summary>
  [McpServerTool(Name = "list_holding_sales", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List the sales recorded in one of the signed-in user's accounts, newest first: what was sold, when, the proceeds and the gain or loss. "
      + "Give assetDefinitionId to list the sales of one asset only. Use get_holding_sale_lines for the purchase lots behind one sale."
      + LevelNote
  )]
  public Task<string> ListHoldingSales(
    [Description("The account's id, as list_accounts or get_holdings_overview returned it.")] string accountId,
    [Description("Only sales of this asset: its assetDefinitionId, as a holdings tool returned it. Leave empty for all assets.")] string? assetDefinitionId = null,
    CancellationToken cancellationToken = default
  )
  {
    var query = new Dictionary<string, string> { ["accountId"] = ToolArguments.RequireId(nameof(accountId), accountId) };
    var asset = ToolArguments.OptionalId(nameof(assetDefinitionId), assetDefinitionId);
    if (asset != null)
    {
      query["assetDefinitionId"] = asset;
    }

    return _tivApi.GetJsonAsync("tracking/holdings/sales", query, cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/sales/{saleId}/lines
  /// </summary>
  [McpServerTool(Name = "get_holding_sale_lines", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("Get the purchase lots behind one recorded sale: for each lot the quantity sold, what it cost, how long it was held, and its gain or loss." + LevelNote)]
  public Task<string> GetHoldingSaleLines(
    [Description("The sale's id, as list_holding_sales returned it.")] string saleId,
    CancellationToken cancellationToken = default
  )
  {
    return _tivApi.GetJsonAsync($"tracking/holdings/sales/{ToolArguments.RequireId(nameof(saleId), saleId)}/lines", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/tax-years
  /// </summary>
  [McpServerTool(Name = "list_holdings_tax_years", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List the tax years in which the signed-in user has taxable events from their holdings, newest first. Use one with get_holdings_tax_summary." + LevelNote)]
  public Task<string> ListHoldingsTaxYears(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("tracking/holdings/tax-years", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/tax-summary/{year}
  /// </summary>
  [McpServerTool(Name = "get_holdings_tax_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the tax picture of the signed-in user's holdings for one year: ordinary income, short-term and long-term gains and losses, the net, and the events behind each. "
      + "These are the figures trackItsValue recorded, not tax advice."
      + LevelNote
  )]
  public Task<string> GetHoldingsTaxSummary([Description("The four-digit tax year, for example 2026.")] int year, CancellationToken cancellationToken = default)
  {
    ToolArguments.RequireYear(year);

    return _tivApi.GetJsonAsync($"tracking/holdings/tax-summary/{year}", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/account/{accountId}/journal
  /// </summary>
  [McpServerTool(Name = "get_account_holdings_journal", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("Get the history of non-financial events recorded for one account's holdings, newest first: for example a transfer in kind or a capital contribution." + LevelNote)]
  public Task<string> GetAccountHoldingsJournal(
    [Description("The account's id, as list_accounts or get_holdings_overview returned it.")] string accountId,
    CancellationToken cancellationToken = default
  )
  {
    return _tivApi.GetJsonAsync($"tracking/holdings/account/{ToolArguments.RequireId(nameof(accountId), accountId)}/journal", cancellationToken: cancellationToken);
  }
}
