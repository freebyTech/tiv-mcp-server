using System.Text.Json;
using freebyTech.Common.Metering;
using tivMcp.Api.Models;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Services;

/// <summary>
/// The trackItsValue API's usage endpoints, for the usage meter in freebyTech.Common. The API holds
/// the counts and the limits; this asks it (GET usage/check) and reports to it (POST usage/record)
/// as the user whose calls are being counted. It goes through <see cref="ITivApiClient"/>, so these
/// requests carry the call reference and show up in the timings like any other.
/// </summary>
public class TivUsageClient : IRemoteUsageClient
{
  private const string UsagePath = "usage";

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public TivUsageClient(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <inheritdoc />
  public async Task<UsageCheckResult> CheckAsync(UsageCaller caller, string bucket, CancellationToken cancellationToken = default)
  {
    var json = await _tivApi.GetJsonWithTokenAsync(Token(caller), $"{UsagePath}/check", new Dictionary<string, string> { ["bucket"] = bucket }, cancellationToken);
    return Read(json, bucket);
  }

  /// <inheritdoc />
  public async Task<UsageCheckResult> RecordAsync(UsageCaller caller, UsageRecord record, CancellationToken cancellationToken = default)
  {
    var body = JsonSerializer.Serialize(new UsageRecordRequest { Bucket = record.Bucket, Calls = record.Calls });
    var json = await _tivApi.PostJsonWithTokenAsync(Token(caller), $"{UsagePath}/record", body, cancellationToken);
    return Read(json, record.Bucket);
  }

  /// <summary>
  /// Turns the API's answer into the meter's result. An answer that cannot be read counts as "allowed,
  /// nothing known": the tool's own call to the API is what tells the user about a real problem.
  /// </summary>
  public static UsageCheckResult Read(string json, string bucket)
  {
    UsageCheck? check = null;
    if (!string.IsNullOrWhiteSpace(json))
    {
      try
      {
        check = JsonSerializer.Deserialize<UsageCheck>(json);
      }
      catch (JsonException)
      {
        // Treated as nothing known, below.
      }
    }

    var allowed = check?.Allowed ?? true;
    var dimensions = (check?.Dimensions ?? [])
      .Where(dimension => !string.IsNullOrWhiteSpace(dimension.Name))
      .Select(dimension => new DimensionUsage(dimension.Name!, dimension.Used, dimension.Limit, UsageDecider.Percent(dimension.Used, dimension.Limit), UsageState.Ok))
      .ToList();

    return new UsageCheckResult
    {
      Allowed = allowed,
      State = allowed ? UsageState.Ok : UsageState.Blocked,
      Bucket = bucket,
      Tier = check?.Tier?.Trim() ?? string.Empty,
      Enforcement = ReadEnforcement(check?.Enforcement, allowed, dimensions.Count > 0),
      ResetAtUtc = check?.ResetAtUtc ?? default,
      Dimensions = dimensions,
    };
  }

  private static UsageEnforcementMode ReadEnforcement(JsonElement? value, bool allowed, bool hasLimits)
  {
    if (value is { ValueKind: JsonValueKind.String } name && Enum.TryParse<UsageEnforcementMode>(name.GetString(), ignoreCase: true, out var named))
    {
      return named;
    }
    if (value is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var code) && Enum.IsDefined(typeof(UsageEnforcementMode), code))
    {
      return (UsageEnforcementMode)code;
    }
    // Not said: a refusal means it is enforced, and limits without a mode are taken as enforced
    // so that calls counted here but not yet reported are held to them.
    return !allowed || hasLimits ? UsageEnforcementMode.Enforce : UsageEnforcementMode.Off;
  }

  private static string Token(UsageCaller caller) => caller.BearerToken ?? throw new InvalidOperationException("The usage caller has no access token.");
}
