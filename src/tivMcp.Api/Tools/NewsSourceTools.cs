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
      + "Nothing is fetched by this call: the site is used the next time a backfill is run, with run_news_backfill. "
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
  /// PATCH sources/feeds/{id}
  /// </summary>
  [McpServerTool(Name = "update_news_feed", Title = "Change News Feed Options", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    AdminHint
      + "Change the options of a feed that is already there: its name, address, mode, how often it is read, parser, topics, ticker or terms. "
      + "Give only what should change; everything left empty stays as it is. To empty an option, name it in clear. The id cannot be changed. "
      + "Articles already collected are not touched. An address another feed already collects is refused. "
      + "Read the feed with list_news_sources first, and confirm the change with the user. Repeating a call is safe."
  )]
  public async Task<string> UpdateNewsFeed(
    [Description("The feed's id, as list_news_sources shows it.")] string id,
    [Description("A new name as people read it, at most 200 characters. Leave empty to keep it.")] string? name = null,
    [Description("A new RSS or Atom address (for mode 'news_sitemap', the sitemap's), starting with https:// or http://. Leave empty to keep it.")] string? url = null,
    [Description("'fulltext_rss', 'fetch_page', 'rss_only' or 'news_sitemap'. Leave empty to keep it.")] string? mode = null,
    [Description("How often the feed is read, in minutes, 5 to 10080. Leave empty to keep it.")] int? pollMinutes = null,
    [Description("A source-specific parser; list_news_sources shows them under options. Leave empty to keep it.")] string? parser = null,
    [Description("Topics added to every article from this feed, replacing the ones it has. Lower-case with underscores, at most 10. Leave empty to keep them.")] string[]? topics = null,
    [Description("For a feed about one ticker only: the ticker, for example 'NVDA'. Leave empty to keep it.")] string? ticker = null,
    [Description("What is known about reuse of the publisher's content. Leave empty to keep it.")] string? terms = null,
    [Description("The address of the publisher's terms of use. Leave empty to keep it.")] string? termsUrl = null,
    [Description("Options to empty: any of 'parser', 'topics', 'ticker', 'terms', 'termsUrl'. Leave empty for none.")] string[]? clear = null,
    CancellationToken cancellationToken = default
  )
  {
    var source = RequireSourceId(nameof(id), id, allowUpperCase: true);
    var changes = new Dictionary<string, object?>();
    if (ToolArguments.OptionalText(nameof(name), name) is { } newName)
    {
      changes["name"] = newName;
    }
    if (!string.IsNullOrWhiteSpace(url))
    {
      changes["url"] = RequireWebAddress(nameof(url), url);
    }
    if (!string.IsNullOrWhiteSpace(mode))
    {
      changes["mode"] = ToolArguments.RequireOneOf(nameof(mode), mode, FeedModes);
    }
    if (pollMinutes.HasValue)
    {
      ToolArguments.RequireRange(nameof(pollMinutes), pollMinutes.Value, 5, 10080);
      changes["poll_minutes"] = pollMinutes.Value;
    }
    if (ToolArguments.OptionalText(nameof(parser), parser) is { } newParser)
    {
      changes["parser"] = newParser.ToLowerInvariant();
    }
    if (CleanList(topics) is { } newTopics)
    {
      changes["topics"] = newTopics;
    }
    if (ToolArguments.OptionalText(nameof(ticker), ticker) is { } newTicker)
    {
      changes["ticker"] = newTicker.ToUpperInvariant();
    }
    if (ToolArguments.OptionalText(nameof(terms), terms) is { } newTerms)
    {
      changes["terms"] = newTerms;
    }
    if (!string.IsNullOrWhiteSpace(termsUrl))
    {
      changes["terms_url"] = RequireWebAddress(nameof(termsUrl), termsUrl);
    }
    ApplyClear(changes, clear, FeedClearable);

    return await ChangeAsync($"{SourcesPath}/feeds/{Uri.EscapeDataString(source)}", changes, cancellationToken);
  }

  /// <summary>
  /// PATCH sources/backfill-sites/{id}
  /// </summary>
  [McpServerTool(Name = "update_news_backfill_site", Title = "Change News Backfill Site Options", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
  [Description(
    AdminHint
      + "Change the options of a backfill site that is already there: its address, the pattern an article address must match, the sitemaps to start from, which child sitemaps are read, or the fewest words a page needs. "
      + "Give only what should change; everything left empty stays as it is. To empty an option, name it in clear. The id cannot be changed. "
      + "It applies to backfills run from now on; what was collected is not touched. Confirm the change with the user. Repeating a call is safe."
  )]
  public async Task<string> UpdateNewsBackfillSite(
    [Description("The site's id, as list_news_sources shows it.")] string id,
    [Description("A new site address, for example 'https://www.cnbc.com'. Leave empty to keep it.")] string? site = null,
    [Description("A new regular expression that an article's address must match. Leave empty to keep it.")] string? urlPattern = null,
    [Description("The sitemaps to start from, replacing the ones it has. At most 50. Leave empty to keep them.")] string[]? sitemaps = null,
    [Description("A regular expression: only child sitemaps whose address matches it are read. Leave empty to keep it.")] string? childKeep = null,
    [Description("Pages with this many words or fewer are not stored, 0 to 20000. Leave empty to keep it.")] int? minWords = null,
    [Description("Options to empty: 'sitemaps' (then the ones the site's robots.txt declares are used) or 'childKeep' (then every child sitemap is read). Leave empty for none.")]
      string[]? clear = null,
    CancellationToken cancellationToken = default
  )
  {
    var source = RequireSourceId(nameof(id), id, allowUpperCase: true);
    var changes = new Dictionary<string, object?>();
    if (!string.IsNullOrWhiteSpace(site))
    {
      changes["site"] = RequireWebAddress(nameof(site), site);
    }
    if (ToolArguments.OptionalText(nameof(urlPattern), urlPattern) is { } newPattern)
    {
      changes["url_pattern"] = newPattern;
    }
    if (CleanList(sitemaps) is { } newSitemaps)
    {
      changes["sitemaps"] = newSitemaps.Select((sitemap, index) => RequireWebAddress($"{nameof(sitemaps)} entry {index + 1}", sitemap)).ToList();
    }
    if (ToolArguments.OptionalText(nameof(childKeep), childKeep) is { } newChildKeep)
    {
      changes["child_keep"] = newChildKeep;
    }
    if (minWords.HasValue)
    {
      ToolArguments.RequireRange(nameof(minWords), minWords.Value, 0, 20000);
      changes["min_words"] = minWords.Value;
    }
    ApplyClear(changes, clear, SiteClearable);

    return await ChangeAsync($"{SourcesPath}/backfill-sites/{Uri.EscapeDataString(source)}", changes, cancellationToken);
  }

  /// <summary>
  /// POST sources/backfill-sites/{id}/runs
  /// </summary>
  [McpServerTool(Name = "run_news_backfill", Title = "Run News Backfill", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
  [Description(
    AdminHint
      + "Ask the news collector to backfill one registered site for a range of days: it reads the site's sitemaps for article addresses dated in the range and queues the ones it does not have. "
      + "This only starts the work. The pages are then fetched over the following hours, at the polite pace each site allows, so nothing is collected yet when this answers. "
      + "Follow it with get_news_backfill_status. One backfill a site at a time, at most 366 days each; a site that is switched off is refused. "
      + "News is collected in production only: elsewhere this is refused, because nothing would run it. Confirm the site and the days with the user first."
  )]
  public async Task<string> RunNewsBackfill(
    [Description("The backfill site's id, as list_news_sources shows it.")] string id,
    [Description("The first day to collect, as YYYY-MM-DD, for example '2026-11-01'.")] string since,
    [Description("The day after the last day to collect, as YYYY-MM-DD, for example '2026-12-01' for all of November.")] string until,
    CancellationToken cancellationToken = default
  )
  {
    var source = RequireSourceId(nameof(id), id, allowUpperCase: true);
    var first = RequireDay(nameof(since), since);
    var end = RequireDay(nameof(until), until);
    if (first >= end)
    {
      throw new McpException("since must be a day before until.");
    }
    if (end.DayNumber - first.DayNumber > 366)
    {
      throw new McpException("At most 366 days in one backfill. Ask for a shorter range, or several one after another.");
    }
    var body = JsonSerializer.Serialize(new Dictionary<string, string> { ["since"] = first.ToString("yyyy-MM-dd"), ["until"] = end.ToString("yyyy-MM-dd") });

    try
    {
      return await _finApi.PostJsonAsync($"{SourcesPath}/backfill-sites/{Uri.EscapeDataString(source)}/runs", body, cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Asking for the backfill failed.",
        failure.OutcomeUnknown ? "It may or may not have been asked for. Check with get_news_backfill_status before retrying." : "No backfill was started."
      );
    }
  }

  /// <summary>
  /// GET sources/backfill-sites/{id}/runs
  /// </summary>
  [McpServerTool(Name = "get_news_backfill_status", Title = "Get News Backfill Status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    AdminHint
      + "How a site's backfills are going: its latest requests (pending, running, done or failed, with how many article addresses were found and queued), "
      + "how many queued addresses are still waiting to be fetched, and the queue by outcome (ok is stored; the others say why a page was not)."
  )]
  public Task<string> GetNewsBackfillStatus([Description("The backfill site's id, as list_news_sources shows it.")] string id, CancellationToken cancellationToken = default)
  {
    var source = RequireSourceId(nameof(id), id, allowUpperCase: true);

    return _finApi.GetJsonAsync($"{SourcesPath}/backfill-sites/{Uri.EscapeDataString(source)}/runs", null, cancellationToken);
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

  // Option names as a tool caller writes them, and the field each one empties.
  private static readonly Dictionary<string, (string Field, object? Empty)> FeedClearable = new(StringComparer.OrdinalIgnoreCase)
  {
    ["parser"] = ("parser", null),
    ["topics"] = ("topics", null),
    ["ticker"] = ("ticker", null),
    ["terms"] = ("terms", null),
    ["termsUrl"] = ("terms_url", null),
  };

  private static readonly Dictionary<string, (string Field, object? Empty)> SiteClearable = new(StringComparer.OrdinalIgnoreCase)
  {
    ["sitemaps"] = ("sitemaps", Array.Empty<string>()),
    ["childKeep"] = ("child_keep", null),
  };

  private static void ApplyClear(Dictionary<string, object?> changes, string[]? clear, Dictionary<string, (string Field, object? Empty)> clearable)
  {
    foreach (var option in CleanList(clear) ?? [])
    {
      if (!clearable.TryGetValue(option, out var target))
      {
        throw new McpException($"clear can only name: {string.Join(", ", clearable.Keys)}. '{option}' cannot be emptied.");
      }
      if (changes.ContainsKey(target.Field))
      {
        throw new McpException($"'{option}' is given a new value and named in clear. Do one or the other.");
      }
      changes[target.Field] = target.Empty;
    }
  }

  private async Task<string> ChangeAsync(string path, Dictionary<string, object?> changes, CancellationToken cancellationToken)
  {
    if (changes.Count == 0)
    {
      throw new McpException("Nothing to change: give at least one option a new value, or name one in clear.");
    }
    try
    {
      return await _finApi.PatchJsonAsync(path, JsonSerializer.Serialize(changes), cancellationToken);
    }
    catch (TivCallFailedException failure)
    {
      throw failure.During(
        "Changing the source failed.",
        failure.OutcomeUnknown ? "It may or may not have been changed. Check with list_news_sources; repeating the call is safe." : "Nothing was changed."
      );
    }
  }

  private static DateOnly RequireDay(string name, string? value)
  {
    var text = ToolArguments.RequireText(name, value);
    if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day))
    {
      throw new McpException($"{name} must be a day written as YYYY-MM-DD, for example '2026-11-01'.");
    }
    return day;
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
