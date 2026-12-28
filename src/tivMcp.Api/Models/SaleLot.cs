using System.ComponentModel;
using System.Text.Json.Serialization;

namespace tivMcp.Api.Models;

/// <summary>
/// How much of one purchase lot goes into a sale, a swap or a transfer. The lots of a call say
/// together how much is disposed of and from where, which decides the cost basis and the term.
/// </summary>
public class SaleLot
{
  /// <summary>
  /// The lot's holding id.
  /// </summary>
  [JsonPropertyName("holdingId")]
  [Description("The lot's holdingId, as list_open_lots returned it.")]
  public string HoldingId { get; set; }

  /// <summary>
  /// The quantity taken from this lot.
  /// </summary>
  [JsonPropertyName("quantity")]
  [Description("How many units come from this lot. More than zero, and no more than the lot has left.")]
  public decimal Quantity { get; set; }

  /// <summary>
  /// The account category this lot's proceeds go into.
  /// </summary>
  [JsonPropertyName("categoryId")]
  [Description("For a sale only: the account category this lot's proceeds go into, as list_holding_sale_categories returned it. Leave empty for the sale's own category.")]
  public string? CategoryId { get; set; }
}
