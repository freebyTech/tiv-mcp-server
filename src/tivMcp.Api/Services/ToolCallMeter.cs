using System.Globalization;
using freebyTech.Common.Metering;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Services;

/// <summary>
/// Counts tool calls against the user's monthly allowance through the usage meter in
/// freebyTech.Common. The counts and the limits live in the trackItsValue API, per plan; nothing
/// about them is known here. By default the meter works from memory and syncs with the API in the
/// background, so a tool call does not wait on it (see the README).
/// </summary>
public class ToolCallMeter : IToolCallMeter
{
  /// <summary>The name of the allowance tool calls count against in the API.</summary>
  public const string Bucket = "mcp-tool";

  private readonly IUsageMeter _meter;

  /// <summary>
  /// Constructor.
  /// </summary>
  public ToolCallMeter(IUsageMeter meter)
  {
    _meter = meter;
  }

  /// <inheritdoc />
  public async Task<string?> RefusalAsync(CancellationToken cancellationToken = default)
  {
    // When the API cannot be asked the meter lets the call go ahead and logs why: if the API is
    // refusing this user or is down, the tool's own call says so with the right reason.
    var check = await _meter.CheckAsync(Bucket, cancellationToken);
    return check.Allowed ? null : DescribeRefusal(check);
  }

  /// <inheritdoc />
  public Task RecordAsync(CancellationToken cancellationToken = default)
  {
    // Never fails the tool call it reports: the meter logs a report that could not be made.
    return _meter.RecordAsync(new UsageRecord(Bucket), cancellationToken);
  }

  /// <summary>
  /// The sentence an assistant is given when the month's allowance is used up.
  /// </summary>
  public static string DescribeRefusal(UsageCheckResult check)
  {
    var calls = check.Dimensions.FirstOrDefault(dimension => string.Equals(dimension.Name, "calls", StringComparison.OrdinalIgnoreCase));
    var plan = string.IsNullOrWhiteSpace(check.Tier) ? "the user's plan" : $"the {check.Tier.Trim()} plan";

    var used = calls?.Limit is { } limit
      ? $"This month's assistant tool calls are used up: {limit.ToString("N0", CultureInfo.InvariantCulture)} are included in {plan}."
      : $"This month's assistant tool calls included in {plan} are used up.";
    var reset = check.ResetAtUtc != default ? $" The count starts again on {check.ResetAtUtc.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)} (UTC)." : " The count starts again next month.";
    var more = string.Equals(check.Tier?.Trim(), "free", StringComparison.OrdinalIgnoreCase) ? " A paid plan includes more." : string.Empty;

    return $"{used}{reset} Nothing was done, and retrying before then will not help.{more}";
  }
}
