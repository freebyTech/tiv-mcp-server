using System.ComponentModel;
using System.Text.Json.Serialization;

namespace tivMcp.Api.Models;

/// <summary>
/// The user's answer to one split question: whether the share count they entered for a lot
/// already includes a stock split, or the split still has to be applied to it.
/// </summary>
public class SplitAnswer
{
  /// <summary>
  /// The lot's holding id.
  /// </summary>
  [JsonPropertyName("holdingId")]
  [Description("The lot's holdingId, as list_holding_split_questions returned it.")]
  public string HoldingId { get; set; }

  /// <summary>
  /// The split's id.
  /// </summary>
  [JsonPropertyName("assetSplitId")]
  [Description("The split's assetSplitId, as list_holding_split_questions returned it.")]
  public string AssetSplitId { get; set; }

  /// <summary>
  /// True to apply the split to the lot; false when the lot's count already includes it.
  /// </summary>
  [JsonPropertyName("apply")]
  [Description("True: the lot's share count is from before the split, so change it by the split. False: the count the user entered already includes the split, so leave it.")]
  public bool Apply { get; set; }
}
