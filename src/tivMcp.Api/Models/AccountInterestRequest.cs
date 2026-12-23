using System.Text.Json.Serialization;

namespace tivMcp.Api.Models;

/// <summary>
/// The body of POST accounting/accounts/{accountId}/recurrences/interest: the interest on an
/// account as a person knows it. The API works out the rest of the rule from the kind of account.
/// </summary>
public class AccountInterestRequest
{
  [JsonPropertyName("annualRatePercent")]
  public decimal AnnualRatePercent { get; set; }

  [JsonPropertyName("description")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Description { get; set; }

  [JsonPropertyName("statementCloseDay")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public int? StatementCloseDay { get; set; }

  [JsonPropertyName("graceDays")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public int? GraceDays { get; set; }

  [JsonPropertyName("hasGracePeriod")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public bool? HasGracePeriod { get; set; }

  [JsonPropertyName("method")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Method { get; set; }

  [JsonPropertyName("startsOn")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? StartsOn { get; set; }

  [JsonPropertyName("endsOn")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? EndsOn { get; set; }
}

/// <summary>
/// What this server reads of the recurring rule the API returns.
/// </summary>
public class SavedAccountInterest
{
  [JsonPropertyName("id")]
  public string? Id { get; set; }

  [JsonPropertyName("description")]
  public string? Description { get; set; }

  [JsonPropertyName("percent")]
  public decimal? Percent { get; set; }

  /// <summary>0 = posts when the month's budget closes, 1 = posts when the account month closes.</summary>
  [JsonPropertyName("materializationMode")]
  public int? MaterializationMode { get; set; }

  [JsonPropertyName("graceDays")]
  public int? GraceDays { get; set; }
}
