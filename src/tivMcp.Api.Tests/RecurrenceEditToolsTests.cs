using System.Text.Json;
using ModelContextProtocol;
using tivMcp.Api.Services;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class RecurrenceEditToolsTests
{
  private const string RuleId = "0f8fad5b-d9cb-469f-a165-70867728950e";

  private readonly FakeTivApiClient _api = new();

  private RecurrenceEditTools Tools => new(_api);

  [Fact]
  public async Task UpdateRecurrence_sends_only_what_was_given_in_the_apis_names()
  {
    await Tools.UpdateRecurrence($" {RuleId} ", enabled: false, amount: 1300.50m, dayOfMonth: 3, endsOn: "2027-06-30", description: " Rent (new) ");

    var sent = Assert.Single(_api.Patches);
    Assert.Equal($"accounting/recurrences/{RuleId}", sent.Path);
    Assert.Equal("""{"isEnabled":false,"amount":1300.50,"relevantDay":3,"endsOn":"2027-06-30","description":"Rent (new)"}""", sent.Body);
  }

  [Fact]
  public async Task UpdateRecurrence_can_resume_a_rule_and_clear_its_end()
  {
    await Tools.UpdateRecurrence(RuleId, enabled: true, secondDayOfMonth: 16, clearEndsOn: true);

    Assert.Equal("""{"isEnabled":true,"relevantDay2":16,"clearEndsOn":true}""", Assert.Single(_api.Patches).Body);
  }

  [Fact]
  public async Task UpdateRecurrence_checks_its_arguments_before_anything_is_sent()
  {
    var nothing = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence(RuleId));
    var badId = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence("rule-1", enabled: false));
    var both = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence(RuleId, endsOn: "2027-01-01", clearEndsOn: true));
    var badDay = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence(RuleId, dayOfMonth: 32));
    var badSecond = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence(RuleId, secondDayOfMonth: 0));
    var badDate = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence(RuleId, endsOn: "June 30"));
    var longName = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateRecurrence(RuleId, description: new string('x', 129)));

    Assert.StartsWith("Nothing to change", nothing.Message);
    Assert.Contains("recurrenceId", badId.Message);
    Assert.Equal("Give endsOn or set clearEndsOn, not both.", both.Message);
    Assert.Contains("dayOfMonth", badDay.Message);
    Assert.Contains("secondDayOfMonth", badSecond.Message);
    Assert.StartsWith("endsOn must be a date written as YYYY-MM-DD", badDate.Message);
    Assert.Equal("description can be at most 128 characters.", longName.Message);
    Assert.Empty(_api.Patches);
  }

  [Fact]
  public async Task A_change_the_api_refuses_says_nothing_was_changed()
  {
    _api.PatchFailure = new TivCallFailedException("trackItsValue refused this request: This rule has no fixed amount to change.", 400, "trackItsValue API", "ref12345");

    var refused = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.UpdateRecurrence(RuleId, amount: 50m));

    Assert.StartsWith("Changing the recurring item failed.", refused.Message);
    Assert.Contains("no fixed amount", refused.Message);
    Assert.EndsWith("Nothing was changed.", refused.Message);
  }

  [Fact]
  public async Task DeleteRecurrence_is_one_delete_and_says_so()
  {
    var answer = await Tools.DeleteRecurrence(RuleId);

    Assert.Equal($"accounting/recurrences/{RuleId}", Assert.Single(_api.Deletes).Path);
    Assert.Equal($"Recurring item {RuleId} was deleted.", answer);
    await Assert.ThrowsAsync<McpException>(() => Tools.DeleteRecurrence("nope"));
  }

  [Fact]
  public async Task RunRecurrenceNow_posts_for_today_unless_a_day_is_given()
  {
    await Tools.RunRecurrenceNow(RuleId);
    await Tools.RunRecurrenceNow(RuleId, " 2026-12-31 ");

    Assert.Equal($"accounting/recurrences/{RuleId}/materialize", _api.Posts[0].Path);
    Assert.Equal($"accounting/recurrences/{RuleId}/materialize?through=2026-12-31", _api.Posts[1].Path);
    await Assert.ThrowsAsync<McpException>(() => Tools.RunRecurrenceNow(RuleId, "tomorrow"));
    Assert.Equal(2, _api.Posts.Count);
  }
}
