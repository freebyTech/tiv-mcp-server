using freebyTech.Common.Metering;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using tivMcp.Api.Services;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// The tool call allowance: the API is asked whether another call is allowed and told when calls
/// have been made. The limits are the API's; a problem with the count never fails a tool call.
/// By default the asking and telling happen in the background, not once per tool call.
/// </summary>
public class ToolCallMeterTests
{
  private const string UsedUp =
    """{"allowed":false,"state":"Blocked","bucket":"mcp-tool","tier":"free","enforcement":"Enforce","resetAtUtc":"2026-12-01T00:00:00Z","dimensions":[{"name":"calls","used":2000,"limit":2000,"percent":100,"state":"Critical"}]}""";

  private sealed class FixedCaller : IUsageCallerAccessor
  {
    public UsageCaller? Current { get; set; } = new("auth0|test-user", "user-token");
  }

  private readonly FakeTivApiClient _api = new();
  private readonly RecordingLogger<RemoteUsageMeter> _log = new();
  private readonly FixedCaller _caller = new();
  private readonly RemoteUsageBuffer _buffer = new();
  private readonly UsageMeteringOptions _options = new() { Store = UsageMeteringOptions.ApiStore, SyncMode = UsageSyncMode.Foreground };

  private ToolCallMeter Meter => new(new RemoteUsageMeter(_caller, new TivUsageClient(_api), _buffer, Microsoft.Extensions.Options.Options.Create(_options).AsMonitor(), _log));

  private Task<int> Sync() => _buffer.SyncAsync(new TivUsageClient(_api), _options, NullLogger.Instance);

  [Fact]
  public async Task Asks_the_api_about_the_tool_call_allowance_as_the_user()
  {
    await Meter.RefusalAsync();

    var call = Assert.Single(_api.Calls);
    Assert.Equal("usage/check", call.Path);
    Assert.Equal("mcp-tool", Assert.Single(call.Query!).Value);
    Assert.Equal("bucket", Assert.Single(call.Query!).Key);
    Assert.Equal("user-token", Assert.Single(_api.Tokens));
  }

  [Theory]
  [InlineData("""{"allowed":true,"tier":"free","dimensions":[{"name":"calls","used":1999,"limit":2000}]}""")]
  [InlineData("""{"allowed":true,"tier":"admin","dimensions":[]}""")]
  [InlineData("{}")]
  [InlineData("")]
  [InlineData("not json")]
  public async Task A_call_goes_ahead_unless_the_api_says_no(string answer)
  {
    _api.JsonToReturn = answer;

    Assert.Null(await Meter.RefusalAsync());
  }

  [Fact]
  public async Task When_the_allowance_is_used_up_the_reason_gives_the_limit_the_plan_and_the_reset_date()
  {
    _api.JsonToReturn = UsedUp;

    Assert.Equal(
      "This month's assistant tool calls are used up: 2,000 are included in the free plan. The count starts again on December 1, 2026 (UTC). "
        + "Nothing was done, and retrying before then will not help. A paid plan includes more.",
      await Meter.RefusalAsync()
    );
  }

  private static UsageCheckResult Refused(string tier, DateTime resetAtUtc, params DimensionUsage[] dimensions) =>
    new()
    {
      Allowed = false,
      State = UsageState.Blocked,
      Bucket = ToolCallMeter.Bucket,
      Tier = tier,
      Enforcement = UsageEnforcementMode.Enforce,
      ResetAtUtc = resetAtUtc,
      Dimensions = dimensions,
    };

  [Fact]
  public void A_paid_plan_is_not_told_to_upgrade()
  {
    var check = Refused(
      "paid",
      new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
      new DimensionUsage("tokens", 5, 5, 100, UsageState.Critical),
      new DimensionUsage("calls", 10000, 10000, 100, UsageState.Critical)
    );

    Assert.Equal(
      "This month's assistant tool calls are used up: 10,000 are included in the paid plan. The count starts again on January 1, 2027 (UTC). Nothing was done, and retrying before then will not help.",
      ToolCallMeter.DescribeRefusal(check)
    );
  }

  [Fact]
  public void A_refusal_without_numbers_still_reads_as_a_sentence()
  {
    Assert.Equal(
      "This month's assistant tool calls included in the user's plan are used up. The count starts again next month. Nothing was done, and retrying before then will not help.",
      ToolCallMeter.DescribeRefusal(TivUsageClient.Read("""{"allowed":false}""", ToolCallMeter.Bucket))
    );
  }

  [Fact]
  public async Task When_the_check_itself_fails_the_call_goes_ahead_and_the_failure_is_logged()
  {
    _api.GetFailures["usage/check"] = new McpException("The trackItsValue API could not be reached.");

    Assert.Null(await Meter.RefusalAsync());
    Assert.Contains("could not be checked", Assert.Single(_log.Entries).Message);
  }

  [Fact]
  public async Task In_the_foreground_each_call_is_reported_to_the_api_as_it_happens()
  {
    await Meter.RecordAsync();

    var post = Assert.Single(_api.Posts);
    Assert.Equal("usage/record", post.Path);
    Assert.Equal("""{"bucket":"mcp-tool","calls":1}""", post.Body);
    Assert.Equal("user-token", Assert.Single(_api.Tokens));
  }

  [Fact]
  public async Task A_report_that_fails_is_logged_and_does_not_fail_the_tool_call()
  {
    _api.PostFailure = new McpException("The trackItsValue API is busy.");

    await Meter.RecordAsync();

    Assert.Contains("could not be recorded", Assert.Single(_log.Entries).Message);
  }

  [Fact]
  public async Task Nobody_signed_in_is_neither_checked_nor_counted()
  {
    _caller.Current = null;

    Assert.Null(await Meter.RefusalAsync());
    await Meter.RecordAsync();

    Assert.Empty(_api.Calls);
    Assert.Empty(_api.Posts);
  }

  // ---- In the background (the server's default) ----

  [Fact]
  public async Task In_the_background_only_the_users_first_tool_call_asks_the_api_and_none_reports()
  {
    _options.SyncMode = UsageSyncMode.Background;
    _api.JsonToReturn = """{"allowed":true,"tier":"free","enforcement":"Enforce","resetAtUtc":"2099-01-01T00:00:00Z","dimensions":[{"name":"calls","used":10,"limit":2000}]}""";

    for (var i = 0; i < 5; i++)
    {
      Assert.Null(await Meter.RefusalAsync());
      await Meter.RecordAsync();
    }

    Assert.Single(_api.Calls);
    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task In_the_background_a_sync_reports_all_the_calls_made_since_the_last_one_in_one_request_as_the_user()
  {
    _options.SyncMode = UsageSyncMode.Background;
    _api.JsonToReturn = """{"allowed":true,"tier":"free","enforcement":"Enforce","resetAtUtc":"2099-01-01T00:00:00Z","dimensions":[{"name":"calls","used":10,"limit":2000}]}""";
    for (var i = 0; i < 3; i++)
    {
      await Meter.RefusalAsync();
      await Meter.RecordAsync();
    }

    Assert.Equal(1, await Sync());

    var post = Assert.Single(_api.Posts);
    Assert.Equal("usage/record", post.Path);
    Assert.Equal("""{"bucket":"mcp-tool","calls":3}""", post.Body);
    Assert.Equal(["user-token", "user-token"], _api.Tokens);

    // Nothing more to say until the user calls again.
    Assert.Equal(0, await Sync());
    Assert.Single(_api.Posts);
  }

  [Fact]
  public async Task In_the_background_calls_not_yet_reported_still_count_toward_the_limit()
  {
    _options.SyncMode = UsageSyncMode.Background;
    _api.JsonToReturn = """{"allowed":true,"tier":"free","enforcement":"Enforce","resetAtUtc":"2099-01-01T00:00:00Z","dimensions":[{"name":"calls","used":1999,"limit":2000}]}""";

    Assert.Null(await Meter.RefusalAsync());
    await Meter.RecordAsync();

    Assert.StartsWith("This month's assistant tool calls are used up: 2,000 are included in the free plan.", await Meter.RefusalAsync());
    Assert.Empty(_api.Posts);
    Assert.Single(_api.Calls);
  }

  [Fact]
  public async Task An_answer_that_gives_limits_but_not_how_they_are_applied_is_taken_as_enforced()
  {
    var check = TivUsageClient.Read("""{"allowed":true,"tier":"free","dimensions":[{"name":"calls","used":1,"limit":2}]}""", ToolCallMeter.Bucket);
    Assert.Equal(UsageEnforcementMode.Enforce, check.Enforcement);
    Assert.Equal(50, check.Dimensions.Single().Percent);

    Assert.Equal(UsageEnforcementMode.Monitor, TivUsageClient.Read("""{"allowed":true,"enforcement":1,"dimensions":[{"name":"calls","used":1,"limit":2}]}""", ToolCallMeter.Bucket).Enforcement);
    Assert.Equal(UsageEnforcementMode.Monitor, TivUsageClient.Read("""{"allowed":true,"enforcement":"monitor"}""", ToolCallMeter.Bucket).Enforcement);
    Assert.Equal(UsageEnforcementMode.Off, TivUsageClient.Read("""{"allowed":true,"tier":"admin","dimensions":[]}""", ToolCallMeter.Bucket).Enforcement);
    Assert.Equal(UsageEnforcementMode.Enforce, TivUsageClient.Read("""{"allowed":false}""", ToolCallMeter.Bucket).Enforcement);
    await Task.CompletedTask;
  }

  [Fact]
  public void Every_tool_is_counted_except_the_connection_check()
  {
    Assert.False(ToolCallMetering.IsMetered("get_server_info"));
    // The wizard's questions are a fixed list: no service is called and nothing of the user's is read.
    Assert.False(ToolCallMetering.IsMetered("get_budget_wizard_questions"));
    Assert.True(ToolCallMetering.IsMetered("create_budget_from_answers"));
    Assert.True(ToolCallMetering.IsMetered("get_budget_summary"));
    Assert.True(ToolCallMetering.IsMetered("verify_account_transactions"));
    Assert.True(ToolCallMetering.IsMetered("a_tool_added_later"));
  }
}

internal static class OptionsTestExtensions
{
  /// <summary>An options monitor that always gives the same value.</summary>
  public static IOptionsMonitor<T> AsMonitor<T>(this IOptions<T> options)
    where T : class => new FixedMonitor<T>(options.Value);

  private sealed class FixedMonitor<T>(T value) : IOptionsMonitor<T>
  {
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
  }
}
