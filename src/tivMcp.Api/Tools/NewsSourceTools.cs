using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Models;
using tivMcp.Api.Services;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Tools for trackItsValue administrators to see where the financial news comes from and to add
/// to it. Each is one call to the financial news API, which holds the registry, checks every
/// option and refuses anyone who is not an administrator. Only offered where that API is
/// configured (MCPAPP__TIVFINAPIBASEURL).
/// </summary>
[McpServerToolType]
public sealed class NewsSourceTools
{
  private const string SourcesPath = "sources";
  private const string AdminHint = "For trackItsValue administrators only; anyone else is refused. ";
  private const string IdHint = "A short unique id of 3 to 64 lower-case letters, digits or underscores, for example 'ecb_press'. It cannot be changed afterwards.";
  private const string RetryHint = " If this fails after 'Adding the source failed', check with list_news_sources before retrying, so it is not added twice.";

  private static readonly string[] FeedModes = ["fulltext_rss", "fetch_page", "rss_only", "news_sitemap"];

  private readonly ITivFinApiClient _finApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public NewsSourceTools(ITivFinApiClient finApi)
  {
    _finApi = finApi;
  }

  /// <summary>
  /// GET sources
  /// </summary>
  [McpServerTool(Name = "list_news_sources", Title = "List News Sources", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    AdminHint
      + "List where the financial news is collected from: every feed (RSS or Atom) with its options and when it was last read, "
      + "and every backfill site (a publisher whose own sitemaps are walked for older articles). "
      + "'options' in the answer lists the feed modes and parsers a new feed can use. "
      + "The per-ticker feeds (the same feed once per ticker) are counted with their tickers unless includeTickerFeeds is true. "
      + "Call it before add_news_feed or add_news_backfill_site to see whether a source is already there."
  )]
  public Task<string> ListNewsSources(
    [Description("Only sources whose id, name or address contains this text. Leave empty for all.")] string? search = null,
    [Description("True for only the sources that are switched on, false for only those switched off. Leave empty for both.")] bool? enabled = null,
    [Description("True lists every per-ticker feed one by one (a few hundred). False (the default) counts them.")] bool includeTickerFeeds = false,
    CancellationToken cancellationToken = default
  )
  {
    var query = new Dictionary<string, string>();
    var text = ToolArguments.OptionalText(nameof(search), search);
    if (text != null)
    {
      query["q"] = text;
    }
    if (enabled.HasValue)
    {
      query["enabled"] = enabled.Value ? "true" : "false";
    }
    if (includeTickerFeeds)
    {
      query["ticker_feeds"] = "true";
    }

    return _finApi.GetJsonAsync(SourcesPath, query, cancellationToken);
  }

  /// <summary>
  /// POST sources/feeds
  /// </summary>
  [McpServerTool(Name = "add_news_feed", Title = "Add News Feed", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
  [Description(
    AdminHint
      + "Add a feed (RSS or Atom, or a publisher's news sitemap) to collect financial news from. It is read on the collector's next pass, with no restart, and then every pollMinutes. "
      + "mode says how articles are read: 'fulltext_rss' when the feed itself carries the whole article, 'fetch_page' to fetch the linked page (only where the site's robots.txt allows), "
      + "'rss_only' to keep just the feed's title and description (for paywalled publishers; a paywall is never worked around), "
      + "'news_sitemap' when url is not a feed but the publisher's news sitemap (its list of latest articles with dates, usually /news-sitemap.xml): each new page is fetched as for 'fetch_page', and a page that is paywalled or refused is not stored. "
      + "Before adding, read the publisher's terms and record what they say about reuse in terms and termsUrl, or 'review' when nobody has read them yet; confirm the feed with the user first. "
      + "A feed whose id or address is already there is refused. A feed added by mistake can be switched off with set_news_source_enabled, or removed with delete_news_source."
      + RetryHint
  )]
  public async Task<string> AddNewsFeed(
    [Description(IdHint)] string id,
    [Description("The feed's name as people read it, at most 200 characters, for example 'ECB press releases'.")] string name,
    [Description("The feed's RSS or Atom address (for mode 'news_sitemap', the sitemap's address), starting with https:// or http://.")] string url,
    [Description("'fulltext_rss', 'fetch_page', 'rss_only' or 'news_sitemap'.")] string mode,
    [Description("How often the feed is read, in minutes, 5 to 10080. Leave empty for 30.")] int? pollMinutes = null,
    [Description("A source-specific parser, only when the feed needs one; list_news_sources shows them under options. Leave empty otherwise.")] string? parser = null,
    [Description("Topics added to every article from this feed, lower-case with underscores, for example 'ai_models'. At most 10. Leave empty for none.")] string[]? topics = null,
    [Description("For a feed about one ticker only: the ticker, added to every article from it, for example 'NVDA'. Leave empty otherwise.")] string? ticker = null,
    [Description("What is known about reuse of the publisher's content, or 'review' when its terms have not been read yet.")] string? terms = null,
    [Description("The address of the publisher's terms of use.")] string? termsUrl = null,
    [Description("True (the default) adds it switched on. False adds it switched off.")] bool enabled = true,
    CancellationToken cancellationToken = default
  )
  {
    var request = new NewNewsFeedRequest
    {
      Id = RequireSourceId(nameof(id), id),
      Name = ToolArguments.RequireText(nameof(name), name),
      Url = RequireWebAddress(nameof(url), url),
      Mode = ToolArguments.RequireOneOf(nameof(mode), mode, FeedModes),
      PollMinutes = pollMinutes,
      Parser = ToolArguments.OptionalText(nameof(parser), parser)?.ToLowerInvariant(),
      Topics = CleanList(topics),
      Ticker = ToolArguments.OptionalText(nameof(ticker), ticker)?.ToUpperInvariant(),
      Terms = ToolArguments.OptionalText(nameof(terms), terms),
      TermsUrl = string.IsNullOrWhiteSpace(termsUrl) ? null : RequireWebAddress(nameof(termsUrl), termsUrl),
      Enabled = enabled,
    };
    if (pollMinutes.HasValue)
    {
      ToolArguments.RequireRange(nameof(pollMinutes), pollMinutes.Value, 5, 10080);
    }

    return await AddAsync($"{SourcesPath}/feeds", JsonSerializer.Serialize(request), cancellationToken);
  }

  /// <summary>
  /// POST sources/backfill-sites
  /// </summary>
  [McpServerTool(Name = "add_news_backfill_site", Title = "Add News Backfill Site", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
  [Description(
    AdminHint
      + "Register a publisher whose own sitemaps are walked to collect its older articles (a backfill). "
      + "Nothing is fetched by this call: the site is used the next time a backfill is run on the news service, which is not done through these tools. "
      + "urlPattern is a regular expression an article address must match, so that tag, author and video pages are left out, for example 'cnbc\\.com/20\\d\\d/\\d\\d/\\d\\d/'. "
      + "A site whose id or address is already there is refused; confirm the site with the user first."
      + RetryHint
  )]
  public async Task<string> AddNewsBackfillSite(
    [Description(IdHint)] string id,
    [Description("The site's address, for example 'https://www.cnbc.com'.")] string site,
    [Description("A regular expression that an article's address must match.")] string urlPattern,
    [Description("The sitemaps to start from. Leave empty to use the ones the site's robots.txt declares. At most 50.")] string[]? sitemaps = null,
    [Description("A regular expression: only child sitemaps whose address matches it are read, for example 'news-sitemap'. Leave empty to read all.")] string? childKeep = null,
    [Description("Pages with this many words or fewer are not stored, 0 to 20000. Leave empty for 0.")] int? minWords = null,
    [Description("True (the default) adds it switched on. False adds it switched off.")] bool enabled = true,
    CancellationToken cancellationToken = default
  )
  {
    var request = new NewNewsBackfillSiteRequest
    {
      Id = RequireSourceId(nameof(id), id),
      Site = RequireWebAddress(nameof(site), site),
      UrlPattern = ToolArguments.RequireText(nameof(urlPattern), urlPattern),
      Sitemaps = CleanList(sitemaps)?.Select((sitemap, index) => RequireWebAddress($"{nameof(sitemaps)} entry {index + 1}", sitemap)).ToList(),
      ChildKeep = ToolArguments.OptionalText(nameof(childKeep), childKeep),
      MinWords = minWords,
      Enabled = enabled,
    };
    if (minWords.HasValue)
    {
      ToolArguments.RequireRange(nameof(minWords), minWords.Value, 0, 20000);
    }

    return await AddAsync($"{SourcesPath}/backfill-sites", JsonSerializer.Serialize(request), cancellationToken);
  }

  /// <summary>
  /// PUT sources/feeds/{id}/enabled or PUT sources/backfill-sites/{id}/enabled
  /// </summary>
  [McpServerTool(Name = "set_news_source_enabled", Title = "Switch News Source On or Off", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    AdminHint
      + "Switch a news feed or a backfill site on or off. A feed that is off is no longer read; a backfill site that is off is skipped by the next backfill. "
      + "What was already collected stays either way. Confirm with the user first. Repeating a call is safe."
  )]
  public Task<string> SetNewsSourceEnabled(
    [Description("'feed' or 'backfillSite'.")] string kind,
    [Description("The source's id, as list_news_sources shows it.")] string id,
    [Description("True switches it on, false switches it off.")] bool enabled,
    CancellationToken cancellationToken = default
  )
  {
    var collection = ToolArguments.RequireOneOf(nameof(kind), kind, "feed", "backfillSite") == "feed" ? "feeds" : "backfill-sites";
    var source = RequireSourceId(nameof(id), id, allowUpperCase: true);

    return _finApi.PutJsonAsync($"{SourcesPath}/{collection}/{Uri.EscapeDataString(source)}/enabled", enabled ? """{"enabled":true}""" : """{"enabled":false}""", cancellationToken);
  }

  /// <summary>
  /// DELETE sources/feeds/{id} or DELETE sources/backfill-sites/{id}
  /// </summary>
  [McpServerTool(Name = "delete_news_source", Title = "Delete News Source", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    AdminHint
      + "Delete a news feed or a backfill site for good. To only stop collecting from it, use set_news_source_enabled instead: that keeps what was collected. "
      + "A source that has collected articles is refused, with their number, unless deleteArticles is true. "
      + "With deleteArticles true every article collected from it is removed as well, from the search too, and CANNOT be brought back: "
      + "it is for a publisher whose terms turn out not to allow the collection. Tell the user how many articles will go and confirm first. "
      + "Where another source carried the same story, that copy takes the removed article's place. "
      + "A large removal is not finished when this answers: 'done' is false and it carries on by itself; call again with the same arguments to see how far it is. Repeating a call is safe."
  )]
  public async Task<string> DeleteNewsSource(
    [Description("'feed' or 'backfillSite'.")] string kind,
    [Description("The source's id, as list_news_sources shows it.")] string id,
    [Description("True also removes every article collected from it, for good. False (the default) deletes only a source that collected nothing.")] bool deleteArticles = false,
    CancellationToken cancellationToken = default
  )
  {
    var collection = ToolArguments.RequireOneOf(nameof(kind), kind, "feed", "backfillSite") == "feed" ? "feeds" : "backfill-sites";
    var source = RequireSourceId(nameof(id), id, allowUpperCase: true);
    var query = deleteArticles ? new Dictionary<string, string> { ["articles"] = "true" } : null;

    try
    {
      return await _finApi.DeleteAsync($"{SourcesPath}/{collection}/{Uri.EscapeDataString(source)}", query, cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Deleting the source failed.",
        failure.OutcomeUnknown ? "Some of it may have been removed. Check with list_news_sources, and call again to carry on: repeating is safe." : "Nothing was deleted."
      );
    }
  }

  private async Task<string> AddAsync(string path, string body, CancellationToken cancellationToken)
  {
    try
    {
      return await _finApi.PostJsonAsync(path, body, cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During("Adding the source failed.", failure.OutcomeUnknown ? "It may or may not have been added. Check with list_news_sources before retrying." : "Nothing was added.");
    }
  }

  /// <summary>
  /// Checks a source id has the registry's shape, and returns it trimmed and in lower case. An
  /// existing id may hold upper-case letters (the per-ticker feeds do), so naming one keeps its case.
  /// </summary>
  private static string RequireSourceId(string name, string? value, bool allowUpperCase = false)
  {
    var id = ToolArguments.RequireText(name, value);
    if (!allowUpperCase)
    {
      id = id.ToLowerInvariant();
    }
    var wellFormed = id.Length is >= 3 and <= 64 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' || (allowUpperCase && (c is (>= 'A' and <= 'Z') or '-' or '.')));
    if (!wellFormed)
    {
      throw new McpException($"{name} must be 3 to 64 lower-case letters, digits or underscores, for example 'ecb_press'.");
    }
    return id;
  }

  private static string RequireWebAddress(string name, string? value)
  {
    var text = ToolArguments.RequireText(name, value);
    var isWebAddress = Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && string.IsNullOrEmpty(uri.UserInfo);
    if (!isWebAddress)
    {
      throw new McpException($"{name} must be a full web address starting with https:// or http://, without a user name or password.");
    }
    return text;
  }

  private static List<string>? CleanList(string[]? values)
  {
    var kept = (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.Ordinal).ToList();
    return kept.Count == 0 ? null : kept;
  }
}
