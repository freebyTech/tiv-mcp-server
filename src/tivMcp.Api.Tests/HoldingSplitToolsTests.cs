using System.Text.Json;
using ModelContextProtocol;
using tivMcp.Api.Models;
using tivMcp.Api.Services;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class HoldingSplitToolsTests
{
  private const string LotA = "0f8fad5b-d9cb-469f-a165-70867728950e";
  private const string LotB = "16fd2706-8baf-433b-82eb-8c7fada847da";
  private const string SplitId = "c9bf9e57-1685-4c89-bafb-ff5af830be8a";

  private readonly FakeTivApiClient _api = new();

  private HoldingSplitTools Tools => new(_api);

  private static SplitAnswer Answer(string lot, bool apply, string split = SplitId) =>
    new()
    {
      HoldingId = lot,
      AssetSplitId = split,
      Apply = apply,
    };

  [Fact]
  public async Task The_questions_are_a_single_read()
  {
    _api.JsonToReturn = """[{"symbol":"NVDA"}]""";

    var answer = await Tools.ListHoldingSplitQuestions();

    var call = Assert.Single(_api.Calls);
    Assert.Equal("tracking/holdings/splits/questions", call.Path);
    Assert.Null(call.Query);
    Assert.Equal("""[{"symbol":"NVDA"}]""", answer);
  }

  [Fact]
  public async Task The_decisions_are_read_for_every_lot_or_for_one()
  {
    await Tools.ListHoldingSplitDecisions();
    await Tools.ListHoldingSplitDecisions($" {LotA} ");

    Assert.Equal("tracking/holdings/splits/decisions", _api.Calls[0].Path);
    Assert.Null(_api.Calls[0].Query);
    Assert.Equal(LotA, _api.Calls[1].Query!["holdingId"]);
    await Assert.ThrowsAsync<McpException>(() => Tools.ListHoldingSplitDecisions("not-an-id"));
  }

  [Fact]
  public async Task Answers_are_sent_as_the_api_takes_them_in_one_request()
  {
    await Tools.AnswerHoldingSplitQuestions([Answer($" {LotA} ", apply: true), Answer(LotB, apply: false)]);

    var sent = Assert.Single(_api.Posts);
    Assert.Equal("tracking/holdings/splits/answers", sent.Path);
    var answers = JsonDocument.Parse(sent.Body).RootElement.GetProperty("answers");
    Assert.Equal(2, answers.GetArrayLength());
    Assert.Equal(LotA, answers[0].GetProperty("holdingId").GetString());
    Assert.Equal(SplitId, answers[0].GetProperty("assetSplitId").GetString());
    Assert.True(answers[0].GetProperty("apply").GetBoolean());
    Assert.Equal(LotB, answers[1].GetProperty("holdingId").GetString());
    Assert.False(answers[1].GetProperty("apply").GetBoolean());
  }

  [Fact]
  public async Task Bad_answers_are_refused_before_anything_is_sent()
  {
    await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions([]));
    await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions(null!));
    await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions([Answer("not-an-id", true)]));
    await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions([Answer(LotA, true, split: "")]));
    await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions([Answer(LotA, true), null!]));

    var repeated = await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions([Answer(LotA, true), Answer(LotA.ToUpperInvariant(), false)]));
    Assert.Contains("answers[1]", repeated.Message);

    var tooMany = Enumerable.Range(0, HoldingSplitTools.MaxAnswers + 1).Select(_ => Answer(Guid.NewGuid().ToString(), true)).ToArray();
    await Assert.ThrowsAsync<McpException>(() => Tools.AnswerHoldingSplitQuestions(tooMany));

    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task A_refusal_says_nothing_was_changed_and_keeps_the_apis_reason()
  {
    _api.PostFailure = new TivCallFailedException("The June 10, 2024 split is not later than the purchase of one of the lots, so it does not apply to it.", 409, "trackItsValue", "ref12345");

    var error = await Assert.ThrowsAnyAsync<Exception>(() => Tools.AnswerHoldingSplitQuestions([Answer(LotA, true)]));

    Assert.Contains("Recording the split answers failed.", error.Message);
    Assert.Contains("Nothing was changed.", error.Message);
    Assert.Contains("not later than the purchase", error.Message);
  }

  [Fact]
  public async Task When_the_outcome_is_unknown_the_assistant_is_told_how_to_check()
  {
    _api.PostFailure = new TivCallFailedException("No answer.", 0, "trackItsValue", "ref12345");

    var error = await Assert.ThrowsAnyAsync<Exception>(() => Tools.AnswerHoldingSplitQuestions([Answer(LotA, true)]));

    Assert.Contains("may or may not have been saved", error.Message);
    Assert.Contains("list_holding_split_decisions", error.Message);
  }

  [Fact]
  public async Task A_403_passes_through_with_the_apis_words()
  {
    _api.GetFailures["tracking/holdings/splits/questions"] = new TivCallFailedException("Holdings unlock at level 4.", 403, "trackItsValue", "ref12345");

    var error = await Assert.ThrowsAnyAsync<Exception>(() => Tools.ListHoldingSplitQuestions());

    Assert.Contains("Holdings unlock at level 4.", error.Message);
  }
}
