using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Models;
using tivMcp.Api.Services;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Tools for stock splits. trackItsValue applies a split to the signed-in user's lots by itself
/// when it can be sure the entered share count is from before the split. When it cannot be sure
/// (a split that happened before the lot was typed in), it asks, and these tools read those
/// questions and record the user's answers. Each one checks its arguments, sends a single request
/// to the trackItsValue API and returns what the API answered; which splits exist, which lots
/// they concern and what a split does to a lot are all worked out by the API.
/// </summary>
[McpServerToolType]
public sealed class HoldingSplitTools
{
  private const string LevelNote = " Holdings unlock at a higher user level; if the user has not reached it, the call is refused with the reason.";

  /// <summary>
  /// The most answers one call may carry.
  /// </summary>
  public const int MaxAnswers = 100;

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public HoldingSplitTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// GET tracking/holdings/splits/questions
  /// </summary>
  [McpServerTool(Name = "list_holding_split_questions", Title = "List Holding Split Questions", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List the past stock splits that may or may not be in the share counts the signed-in user entered, one entry per lot and split. "
      + "Each gives the split (date, ratio and how it is said, such as '10-for-1 split'), the lot (account, symbol, purchase date, the day it was entered), its share count now and the count it would have if the split were applied. "
      + "The total cost of a lot never changes by a split. An empty list means there is nothing to ask. "
      + "Ask the user about each one in plain numbers ('you entered 5 shares bought in 2021; is that before or after the 10-for-1 split?') and record what they say with answer_holding_split_questions."
      + LevelNote
  )]
  public Task<string> ListHoldingSplitQuestions(CancellationToken cancellationToken = default)
  {
    return _tivApi.GetJsonAsync("tracking/holdings/splits/questions", cancellationToken: cancellationToken);
  }

  /// <summary>
  /// GET tracking/holdings/splits/decisions?holdingId=
  /// </summary>
  [McpServerTool(Name = "list_holding_split_decisions", Title = "List Holding Split Decisions", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List what has been decided about stock splits for the signed-in user's lots, newest split first: for each lot and split, whether the split was applied (and the share count before and after) or the entered count already included it, "
      + "and whether trackItsValue applied it by itself. Use it to explain why a share count changed, or to find the ids for changing an answer with answer_holding_split_questions."
      + LevelNote
  )]
  public Task<string> ListHoldingSplitDecisions(
    [Description("Only the decisions for this lot: its holdingId, as a holdings tool returned it. Leave empty for all of the user's lots.")] string? holdingId = null,
    CancellationToken cancellationToken = default
  )
  {
    var lot = ToolArguments.OptionalId(nameof(holdingId), holdingId);
    var query = lot is null ? null : new Dictionary<string, string> { ["holdingId"] = lot };

    return _tivApi.GetJsonAsync("tracking/holdings/splits/decisions", query, cancellationToken);
  }

  /// <summary>
  /// POST tracking/holdings/splits/answers
  /// </summary>
  [McpServerTool(Name = "answer_holding_split_questions", Title = "Answer Holding Split Questions", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    "Record the user's answers to split questions, or change earlier answers. For each lot and split: apply=true changes the lot by the split (the share count is multiplied by the ratio, the price paid per share divided by it, the total cost unchanged, nothing taxable); "
      + "apply=false records that the count the user entered already includes the split, and takes the split out again if it had been applied, also when trackItsValue applied it by itself. "
      + "Either way the question is not asked again. All the answers are saved or none. Take the ids from list_holding_split_questions or list_holding_split_decisions, never from memory. "
      + "This changes share counts in the user's records: tell the user the count each lot will have and get their yes first. Sending the same answers again changes nothing."
      + LevelNote
  )]
  public async Task<string> AnswerHoldingSplitQuestions(
    [Description("The answers, at least 1 and at most 100, each naming a lot, a split and whether to apply it. A lot and split may appear only once.")] SplitAnswer[] answers,
    CancellationToken cancellationToken = default
  )
  {
    if (answers is null || answers.Length == 0)
    {
      throw new McpException("answers is required: at least one answer, each with a holdingId, an assetSplitId and apply.");
    }
    if (answers.Length > MaxAnswers)
    {
      throw new McpException($"answers has {answers.Length} entries; at most {MaxAnswers} are allowed in one call. Send the rest in a second call.");
    }

    var sent = new List<object>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < answers.Length; i++)
    {
      var answer = answers[i] ?? throw new McpException($"answers[{i}] is empty.");
      var holdingId = ToolArguments.RequireId($"answers[{i}].holdingId", answer.HoldingId);
      var assetSplitId = ToolArguments.RequireId($"answers[{i}].assetSplitId", answer.AssetSplitId);
      if (!seen.Add($"{holdingId}|{assetSplitId}"))
      {
        throw new McpException($"answers[{i}] repeats a lot and split already answered in this call. Give each lot and split one answer.");
      }
      sent.Add(
        new
        {
          holdingId,
          assetSplitId,
          apply = answer.Apply,
        }
      );
    }

    try
    {
      return await _tivApi.PostJsonAsync("tracking/holdings/splits/answers", JsonSerializer.Serialize(new { answers = sent }), cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Recording the split answers failed.",
        failure.OutcomeUnknown ? "The answers may or may not have been saved. Check list_holding_split_decisions before trying again; sending the same answers again is safe." : "Nothing was changed."
      );
    }
  }
}
