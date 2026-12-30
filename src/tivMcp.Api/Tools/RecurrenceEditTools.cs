using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Services;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Tools that change the signed-in user's recurring items: pause, end or adjust a rule, delete one
/// that was never used, and post a rule's due entries now. Each one is a single request to the
/// trackItsValue API, which checks the change against the rule and refuses what does not fit.
/// Setting up a new rule other than account interest (set_up_account_interest) is done on the
/// website, where the item it belongs to is chosen.
/// </summary>
[McpServerToolType]
public sealed class RecurrenceEditTools
{
  private const string IdHint = "The recurring item's id, as list_recurrences or get_account_recurrences returned it.";

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public RecurrenceEditTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// PATCH accounting/recurrences/{recurrenceId}
  /// </summary>
  [McpServerTool(Name = "update_recurrence", Title = "Change Recurring Item", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    "Change a recurring item (a rule that posts a bill, income, payment or interest by itself): pause or resume it, end it on a date, move the day of the month it posts on, or change its amount or name. "
      + "Give only what should change; everything left empty stays as it is. What was already posted is not touched: the change applies from now on. "
      + "To stop a rule that has already posted entries, pause it or give it an end date; delete_recurrence is only for a rule that was never used. "
      + "An amount can be changed only on a rule with a fixed amount: interest and payments that follow the balance are worked out, and are refused with the reason. "
      + "Read the rule with get_recurrence first and confirm the change with the user. Repeating a call is safe."
  )]
  public async Task<string> UpdateRecurrence(
    [Description(IdHint)] string recurrenceId,
    [Description("False pauses the rule so nothing more is posted from it; true resumes it. Leave empty to keep it as it is.")] bool? enabled = null,
    [Description("A new amount, for a rule with a fixed amount. Give it with the same sign the rule has now. Leave empty to keep it.")] decimal? amount = null,
    [Description("A new day of the month to post on, 1 to 31. Leave empty to keep it.")] int? dayOfMonth = null,
    [Description("For a twice-a-month rule: a new second day of the month, 1 to 31. Leave empty to keep it.")] int? secondDayOfMonth = null,
    [Description("The last day the rule applies, written as YYYY-MM-DD. Leave empty to keep it.")] string? endsOn = null,
    [Description("True removes the end date so the rule runs on. Not together with endsOn.")] bool clearEndsOn = false,
    [Description("A new name for the rule, at most 128 characters. Leave empty to keep it.")] string? description = null,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(recurrenceId), recurrenceId);
    var end = ToolArguments.OptionalDate(nameof(endsOn), endsOn);
    if (end != null && clearEndsOn)
    {
      throw new McpException("Give endsOn or set clearEndsOn, not both.");
    }
    if (dayOfMonth.HasValue)
    {
      ToolArguments.RequireRange(nameof(dayOfMonth), dayOfMonth.Value, 1, 31);
    }
    if (secondDayOfMonth.HasValue)
    {
      ToolArguments.RequireRange(nameof(secondDayOfMonth), secondDayOfMonth.Value, 1, 31);
    }
    var name = ToolArguments.OptionalText(nameof(description), description);
    if (name is { Length: > 128 })
    {
      throw new McpException("description can be at most 128 characters.");
    }

    var changes = new Dictionary<string, object>();
    if (enabled.HasValue)
    {
      changes["isEnabled"] = enabled.Value;
    }
    if (amount.HasValue)
    {
      changes["amount"] = amount.Value;
    }
    if (dayOfMonth.HasValue)
    {
      changes["relevantDay"] = dayOfMonth.Value;
    }
    if (secondDayOfMonth.HasValue)
    {
      changes["relevantDay2"] = secondDayOfMonth.Value;
    }
    if (end != null)
    {
      changes["endsOn"] = end;
    }
    if (clearEndsOn)
    {
      changes["clearEndsOn"] = true;
    }
    if (name != null)
    {
      changes["description"] = name;
    }
    if (changes.Count == 0)
    {
      throw new McpException("Nothing to change: give at least one of enabled, amount, dayOfMonth, secondDayOfMonth, endsOn, clearEndsOn or description.");
    }

    try
    {
      return await _tivApi.PatchJsonAsync($"accounting/recurrences/{id}", JsonSerializer.Serialize(changes), cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Changing the recurring item failed.",
        failure.OutcomeUnknown ? "It may or may not have been changed. Check with get_recurrence; repeating the call is safe." : "Nothing was changed."
      );
    }
  }

  /// <summary>
  /// DELETE accounting/recurrences/{recurrenceId}
  /// </summary>
  [McpServerTool(Name = "delete_recurrence", Title = "Delete Recurring Item", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
  [Description(
    "Delete a recurring item that was set up by mistake and never used. It cannot be undone. "
      + "A rule that has posted entries, is linked to a budget, or was live in a month that has been closed is refused with the reason: "
      + "pause it or give it an end date with update_recurrence instead, which stops it from now on and keeps the history it explains. Confirm with the user first."
  )]
  public async Task<string> DeleteRecurrence([Description(IdHint)] string recurrenceId, CancellationToken cancellationToken = default)
  {
    var id = ToolArguments.RequireId(nameof(recurrenceId), recurrenceId);

    try
    {
      await _tivApi.DeleteJsonAsync($"accounting/recurrences/{id}", "{}", cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Deleting the recurring item failed.",
        failure.OutcomeUnknown ? "It may or may not have been deleted. Check with list_recurrences before trying again." : "Nothing was deleted."
      );
    }

    // The API answers a delete with no content.
    return $"Recurring item {id} was deleted.";
  }

  /// <summary>
  /// POST accounting/recurrences/{recurrenceId}/materialize?through=
  /// </summary>
  [McpServerTool(Name = "run_recurrence_now", Title = "Post Recurring Item Now", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Post the entries one recurring item is due, now, the website's 'Run now': everything it should have posted up to a day (today unless another is given) and has not yet. "
      + "Normally trackItsValue posts them by itself when the month is closed; use this when the user wants them in the account already. "
      + "Entries that are already there are not posted again, so repeating a call is safe. The answer says what was posted. A rule that is paused, or is not the user's, is not found."
  )]
  public Task<string> RunRecurrenceNow(
    [Description(IdHint)] string recurrenceId,
    [Description("Post what is due up to this day, written as YYYY-MM-DD. Leave empty for today.")] string? through = null,
    CancellationToken cancellationToken = default
  )
  {
    var id = ToolArguments.RequireId(nameof(recurrenceId), recurrenceId);
    var day = ToolArguments.OptionalDate(nameof(through), through);
    var path = $"accounting/recurrences/{id}/materialize" + (day == null ? string.Empty : $"?through={day}");

    return _tivApi.PostJsonAsync(path, "{}", cancellationToken);
  }
}
