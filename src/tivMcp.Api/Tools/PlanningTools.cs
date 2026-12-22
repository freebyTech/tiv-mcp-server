using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Read-only tools about what is coming and where the user stands: recurring income and bills,
/// the debt payoff plan, what an account received each month, spending by category over time, and
/// the user's notifications. Each one calls a single trackItsValue API endpoint and returns its
/// JSON unchanged.
/// </summary>
[McpServerToolType]
public sealed class PlanningTools
{
  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public PlanningTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// GET accounting/recurrences
  /// </summary>
  [McpServerTool(Name = "list_recurrences", Title = "List Recurring Items", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List everything the signed-in user has set to repeat: paychecks, bills, subscriptions, loan and card payments, interest and fees, each with its amount, schedule and account. "
      + "Use it for questions about what is coming up, what the user is committed to each month, or to forecast cash flow. "
      + "Use get_recurrence_expected_amount for what one of them will be in a given month."
  )]
  public Task<string> ListRecurrences(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("accounting/recurrences", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET accounting/accounts/{accountId}/recurrences
  /// </summary>
  [McpServerTool(Name = "get_account_recurrences", Title = "Get Account Recurring Items", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List what repeats in one of the signed-in user's accounts: for example the interest on a loan or the payment into it. Far smaller than list_recurrences.")]
  public Task<string> GetAccountRecurrences(
    [Description("The account's id, as list_accounts returned it.")] string accountId,
    CancellationToken cancellationToken = default
  )
  {
    return _tivApi.GetJsonAsync($"accounting/accounts/{ToolArguments.RequireId(nameof(accountId), accountId)}/recurrences", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET accounting/recurrences/{recurrenceId}
  /// </summary>
  [McpServerTool(Name = "get_recurrence", Title = "Get Recurring Item", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("Get one repeating entry in full: its amount or rate, schedule, start and end, and the account and budget item it belongs to.")]
  public Task<string> GetRecurrence(
    [Description("The recurrence's id, as list_recurrences or get_account_recurrences returned it.")] string recurrenceId,
    CancellationToken cancellationToken = default
  )
  {
    return _tivApi.GetJsonAsync($"accounting/recurrences/{ToolArguments.RequireId(nameof(recurrenceId), recurrenceId)}", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET accounting/recurrences/{recurrenceId}/expected/{year}/{month}
  /// </summary>
  [McpServerTool(Name = "get_recurrence_expected_amount", Title = "Get Recurring Item Expected Amount", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the amount one repeating entry is expected to be in a given month. For interest and loan payments this follows the balance, so it differs from month to month. "
      + "Use it for questions about a future month."
  )]
  public Task<string> GetRecurrenceExpectedAmount(
    [Description("The recurrence's id, as list_recurrences or get_account_recurrences returned it.")] string recurrenceId,
    [Description("The four-digit year, for example 2027.")] int year,
    [Description("The month, 1 (January) to 12 (December).")] int month,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(recurrenceId), recurrenceId);
    ToolArguments.RequireYear(year);
    ToolArguments.RequireMonth(month);

    return _tivApi.GetJsonAsync($"accounting/recurrences/{id}/expected/{year}/{month}", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET budgeting/debt-snowball/plans/active
  /// </summary>
  [McpServerTool(Name = "get_debt_payoff_plan", Title = "Get Debt Payoff Plan", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the debt payoff plan the signed-in user has adopted, if any: the strategy (0 = highest interest first, 1 = smallest balance first), the debts in payoff order, the extra payment, the planned payoff dates and how far along each debt is."
  )]
  public async Task<string> GetDebtPayoffPlan(CancellationToken cancellationToken = default)
  {
    var plan = await _tivApi.GetJsonAsync("budgeting/debt-snowball/plans/active", cancellationToken: cancellationToken);

    // The API answers with no content when the user has not adopted a plan.
    return string.IsNullOrWhiteSpace(plan) ? "The user has no active debt payoff plan." : plan;
  }

  /// <summary>
  /// GET accounting/accounts/{accountId}/monthly-deposits?beforeYear=&amp;beforeMonth=&amp;months=
  /// </summary>
  [McpServerTool(Name = "get_account_monthly_deposits", Title = "Get Account Monthly Deposits", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the total paid into one of the signed-in user's accounts in each of the months before a given month. "
      + "For a loan or a card this is what the user has really been paying; for savings, what they have really been putting aside."
  )]
  public Task<string> GetAccountMonthlyDeposits(
    [Description("The account's id, as list_accounts returned it.")] string accountId,
    [Description("The four-digit year of the month to look back from; that month itself is not included.")] int beforeYear,
    [Description("The month to look back from, 1 (January) to 12 (December); that month itself is not included.")] int beforeMonth,
    [Description("How many months to look back, 1 to 36. The default is 6.")] int months = 6,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(accountId), accountId);
    ToolArguments.RequireYear(beforeYear);
    ToolArguments.RequireMonth(beforeMonth);
    ToolArguments.RequireRange(nameof(months), months, 1, 36);

    var query = new Dictionary<string, string>
    {
      ["beforeYear"] = beforeYear.ToString(CultureInfo.InvariantCulture),
      ["beforeMonth"] = beforeMonth.ToString(CultureInfo.InvariantCulture),
      ["months"] = months.ToString(CultureInfo.InvariantCulture),
    };
    return _tivApi.GetJsonAsync($"accounting/accounts/{id}/monthly-deposits", query, cancellationToken);
  }

  /// <summary>
  /// GET accounting/accounts/{accountId}/actual-months
  /// </summary>
  [McpServerTool(Name = "get_account_activity_months", Title = "Get Account Activity Months", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List the months in which one of the signed-in user's accounts has transactions. Use it to find which months to ask get_accounts_summary for.")]
  public Task<string> GetAccountActivityMonths(
    [Description("The account's id, as list_accounts returned it.")] string accountId,
    CancellationToken cancellationToken = default
  )
  {
    return _tivApi.GetJsonAsync($"accounting/accounts/{ToolArguments.RequireId(nameof(accountId), accountId)}/actual-months", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET budgeting/lineage/category-trends?categoryTemplateId=
  /// </summary>
  [McpServerTool(Name = "get_category_trends", Title = "Get Category Trends", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the budgeted and actual amounts per month for a whole budget category, for example Food or Housing, over all of the user's history. "
      + "Take categoryTemplateId from get_budget_summary with includeTemplates set to true. For single items use list_trend_items and get_item_trends. "
      + "Trends unlock at a higher user level; if the user has not reached it, the call is refused with the reason."
  )]
  public Task<string> GetCategoryTrends(
    [Description("The category template's id, as get_budget_summary with includeTemplates returned it.")] string categoryTemplateId,
    CancellationToken cancellationToken = default
  )
  {
    var query = new Dictionary<string, string> { ["categoryTemplateId"] = ToolArguments.RequireId(nameof(categoryTemplateId), categoryTemplateId) };

    return _tivApi.GetJsonAsync("budgeting/lineage/category-trends", query, cancellationToken);
  }

  /// <summary>
  /// GET budgeting/lineage/groupings
  /// </summary>
  [McpServerTool(Name = "list_trend_groupings", Title = "List Trend Groupings", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List the selections of budget items the signed-in user has saved to follow together over time, for example 'all subscriptions', each with the ids to give get_item_trends. "
      + "Trends unlock at a higher user level; if the user has not reached it, the call is refused with the reason."
  )]
  public Task<string> ListTrendGroupings(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("budgeting/lineage/groupings", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET notifications?unacknowledgedOnly=&amp;take=
  /// </summary>
  [McpServerTool(Name = "list_notifications", Title = "List Notifications", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description("List the signed-in user's trackItsValue notifications, newest first: reminders of bills coming due and other notices waiting for them.")]
  public Task<string> ListNotifications(
    [Description("True (the default) for only the notifications the user has not dismissed yet; false to include dismissed ones.")] bool unacknowledgedOnly = true,
    [Description("How many to return at most, 1 to 100. The default is 20.")] int take = 20,
    CancellationToken cancellationToken = default
  )
  {
    ToolArguments.RequireRange(nameof(take), take, 1, 100);

    var query = new Dictionary<string, string>
    {
      ["unacknowledgedOnly"] = unacknowledgedOnly ? "true" : "false",
      ["take"] = take.ToString(CultureInfo.InvariantCulture),
    };
    return _tivApi.GetJsonAsync("notifications", query, cancellationToken);
  }
}
