using System.Text.Json.Serialization;

namespace tivMcp.Api.Models;

/// <summary>
/// The body of the financial news API's POST sources/feeds: a feed to collect news from.
/// </summary>
public class NewNewsFeedRequest
{
  [JsonPropertyName("id")]
  public string Id { get; set; }

  [JsonPropertyName("name")]
  public string Name { get; set; }

  [JsonPropertyName("url")]
  public string Url { get; set; }

  [JsonPropertyName("mode")]
  public string Mode { get; set; }

  [JsonPropertyName("poll_minutes")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public int? PollMinutes { get; set; }

  [JsonPropertyName("parser")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Parser { get; set; }

  [JsonPropertyName("topics")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public List<string>? Topics { get; set; }

  [JsonPropertyName("ticker")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Ticker { get; set; }

  [JsonPropertyName("terms")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Terms { get; set; }

  [JsonPropertyName("terms_url")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? TermsUrl { get; set; }

  [JsonPropertyName("enabled")]
  public bool Enabled { get; set; }
}

/// <summary>
/// The body of the financial news API's POST sources/backfill-sites: a site whose own sitemaps
/// are walked for older articles.
/// </summary>
public class NewNewsBackfillSiteRequest
{
  [JsonPropertyName("id")]
  public string Id { get; set; }

  [JsonPropertyName("site")]
  public string Site { get; set; }

  [JsonPropertyName("url_pattern")]
  public string UrlPattern { get; set; }

  [JsonPropertyName("sitemaps")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public List<string>? Sitemaps { get; set; }

  [JsonPropertyName("child_keep")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? ChildKeep { get; set; }

  [JsonPropertyName("min_words")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public int? MinWords { get; set; }

  [JsonPropertyName("enabled")]
  public bool Enabled { get; set; }
}
