using System.Text.Json;
using ModelContextProtocol;
using tivMcp.Api.Services;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

/// <summary>
/// Each news source tool is one call to the financial news API: it checks the shape of its
/// arguments, sends them under that API's names and hands the answer back. Who may call, and
/// whether a source is already there, is that API's to decide.
/// </summary>
public class NewsSourceToolsTests
{
  private readonly FakeTivFinApiClient _finApi = new();

  private NewsSourceTools Tools => new(_finApi);

  private JsonElement PostedBody => JsonSerializer.Deserialize<JsonElement>(Assert.Single(_finApi.Posts).Body);

  [Fact]
  public async Task ListNewsSources_asks_for_everything_by_default_and_hands_the_answer_back()
  {
    _finApi.JsonToReturn = """{"feeds":[{"id":"fed_press"}],"backfill_sites":[]}""";

    var answer = await Tools.ListNewsSources();

    var get = Assert.Single(_finApi.Gets);
    Assert.Equal("sources", get.Path);
    Assert.Empty(get.Query!);
    Assert.Equal(_finApi.JsonToReturn, answer);
  }

  [Fact]
  public async Task ListNewsSources_passes_its_filters_on()
  {
    await Tools.ListNewsSources(" fed ", false, true);

    var query = Assert.Single(_finApi.Gets).Query!;
    Assert.Equal(("fed", "false", "true"), (query["q"], query["enabled"], query["ticker_feeds"]));
  }

  [Fact]
  public async Task AddNewsFeed_takes_a_publishers_news_sitemap()
  {
    _finApi.JsonToReturn = """{"id":"ex_news","enabled":true}""";

    await Tools.AddNewsFeed("ex_news", "Example news", "https://news.example.com/news-sitemap.xml", "News_Sitemap");

    var post = Assert.Single(_finApi.Posts);
    Assert.Equal("""{"id":"ex_news","name":"Example news","url":"https://news.example.com/news-sitemap.xml","mode":"news_sitemap","enabled":true}""", post.Body);
  }

  [Fact]
  public async Task AddNewsFeed_sends_only_what_it_is_given()
  {
    _finApi.JsonToReturn = """{"id":"ecb_press","enabled":true}""";

    var answer = await Tools.AddNewsFeed(" ECB_Press ", " ECB press ", "https://www.ecb.europa.eu/rss/press.html", "Fetch_Page");

    var post = Assert.Single(_finApi.Posts);
    Assert.Equal("sources/feeds", post.Path);
    Assert.Equal("""{"id":"ecb_press","name":"ECB press","url":"https://www.ecb.europa.eu/rss/press.html","mode":"fetch_page","enabled":true}""", post.Body);
    Assert.Equal(_finApi.JsonToReturn, answer);
  }

  [Fact]
  public async Task AddNewsFeed_passes_every_option_on_under_the_apis_names()
  {
    await Tools.AddNewsFeed(
      "ai_blog",
      "AI blog",
      "https://example.com/feed.xml",
      "fulltext_rss",
      240,
      " ZeroHedge ",
      ["ai_models", " ai_models ", "macro", " "],
      "nvda",
      " review ",
      "https://example.com/terms",
      false
    );

    var body = PostedBody;
    Assert.Equal(240, body.GetProperty("poll_minutes").GetInt32());
    Assert.Equal("zerohedge", body.GetProperty("parser").GetString());
    Assert.Equal(["ai_models", "macro"], body.GetProperty("topics").EnumerateArray().Select(topic => topic.GetString()));
    Assert.Equal("NVDA", body.GetProperty("ticker").GetString());
    Assert.Equal("review", body.GetProperty("terms").GetString());
    Assert.Equal("https://example.com/terms", body.GetProperty("terms_url").GetString());
    Assert.False(body.GetProperty("enabled").GetBoolean());
  }

  [Fact]
  public async Task AddNewsFeed_checks_its_arguments_before_anything_is_sent()
  {
    const string url = "https://example.com/feed.xml";
    var badId = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("My Feed", "Name", url, "fetch_page"));
    var shortId = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("ab", "Name", url, "fetch_page"));
    var noName = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("my_feed", " ", url, "fetch_page"));
    var badUrl = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("my_feed", "Name", "example.com/feed", "fetch_page"));
    var withPassword = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("my_feed", "Name", "https://me:secret@example.com/feed", "fetch_page"));
    var badMode = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("my_feed", "Name", url, "scrape"));
    var badPoll = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("my_feed", "Name", url, "fetch_page", pollMinutes: 4));
    var badTerms = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsFeed("my_feed", "Name", url, "fetch_page", termsUrl: "terms.html"));

    Assert.StartsWith("id must be 3 to 64 lower-case letters", badId.Message);
    Assert.StartsWith("id must be 3 to 64 lower-case letters", shortId.Message);
    Assert.Equal("name is required.", noName.Message);
    Assert.StartsWith("url must be a full web address", badUrl.Message);
    Assert.StartsWith("url must be a full web address", withPassword.Message);
    Assert.StartsWith("mode must be one of: fulltext_rss, fetch_page, rss_only, news_sitemap", badMode.Message);
    Assert.StartsWith("pollMinutes must be between 5 and 10080", badPoll.Message);
    Assert.StartsWith("termsUrl must be a full web address", badTerms.Message);
    Assert.Empty(_finApi.Posts);
  }

  [Fact]
  public async Task AddNewsBackfillSite_sends_only_what_it_is_given()
  {
    await Tools.AddNewsBackfillSite("Reuters", "https://www.reuters.com", """reuters\.com/(markets|business)/""");

    var post = Assert.Single(_finApi.Posts);
    Assert.Equal("sources/backfill-sites", post.Path);
    var body = PostedBody;
    Assert.Equal(
      ("reuters", "https://www.reuters.com", """reuters\.com/(markets|business)/"""),
      (body.GetProperty("id").GetString(), body.GetProperty("site").GetString(), body.GetProperty("url_pattern").GetString())
    );
    Assert.True(body.GetProperty("enabled").GetBoolean());
    Assert.False(body.TryGetProperty("sitemaps", out _));
    Assert.False(body.TryGetProperty("child_keep", out _));
    Assert.False(body.TryGetProperty("min_words", out _));
  }

  [Fact]
  public async Task AddNewsBackfillSite_passes_every_option_on_under_the_apis_names()
  {
    await Tools.AddNewsBackfillSite("tikr", "https://www.tikr.com", """tikr\.com/blog/""", ["https://www.tikr.com/sitemap.xml"], "en-blog", 400, false);

    var body = PostedBody;
    Assert.Equal(["https://www.tikr.com/sitemap.xml"], body.GetProperty("sitemaps").EnumerateArray().Select(sitemap => sitemap.GetString()));
    Assert.Equal("en-blog", body.GetProperty("child_keep").GetString());
    Assert.Equal(400, body.GetProperty("min_words").GetInt32());
    Assert.False(body.GetProperty("enabled").GetBoolean());
  }

  [Fact]
  public async Task AddNewsBackfillSite_checks_its_arguments_before_anything_is_sent()
  {
    var badSite = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsBackfillSite("reuters", "reuters.com", "x"));
    var noPattern = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsBackfillSite("reuters", "https://www.reuters.com", " "));
    var badSitemap = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsBackfillSite("reuters", "https://www.reuters.com", "x", ["sitemap.xml"]));
    var badWords = await Assert.ThrowsAsync<McpException>(() => Tools.AddNewsBackfillSite("reuters", "https://www.reuters.com", "x", minWords: -1));

    Assert.StartsWith("site must be a full web address", badSite.Message);
    Assert.Equal("urlPattern is required.", noPattern.Message);
    Assert.StartsWith("sitemaps entry 1 must be a full web address", badSitemap.Message);
    Assert.StartsWith("minWords must be between 0 and 20000", badWords.Message);
    Assert.Empty(_finApi.Posts);
  }

  [Fact]
  public async Task Adding_passes_the_apis_refusal_on_and_says_what_it_means()
  {
    _finApi.PostFailure = new TivCallFailedException("trackItsValue refused this request: This is open to administrators only.", 403, "financial news API", "ref12345");
    var refused = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.AddNewsFeed("my_feed", "Name", "https://example.com/feed.xml", "fetch_page"));
    _finApi.PostFailure = new TivCallFailedException("No answer.", 0, "financial news API", "ref12345");
    var unknown = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.AddNewsBackfillSite("reuters", "https://www.reuters.com", "x"));

    Assert.Equal("Adding the source failed. trackItsValue refused this request: This is open to administrators only. Nothing was added.", refused.Message);
    Assert.Equal(403, refused.StatusCode);
    Assert.Equal("Adding the source failed. No answer. It may or may not have been added. Check with list_news_sources before retrying.", unknown.Message);
  }

  [Theory]
  [InlineData("feed", "fed_press", true, "sources/feeds/fed_press/enabled", """{"enabled":true}""")]
  [InlineData("Feed", " yahoo_t_BRK-B ", false, "sources/feeds/yahoo_t_BRK-B/enabled", """{"enabled":false}""")]
  [InlineData("backfillsite", "cnbc", false, "sources/backfill-sites/cnbc/enabled", """{"enabled":false}""")]
  public async Task SetNewsSourceEnabled_is_one_put_for_the_kind_named(string kind, string id, bool enabled, string path, string body)
  {
    await Tools.SetNewsSourceEnabled(kind, id, enabled);

    Assert.Equal((path, body), Assert.Single(_finApi.Puts));
  }

  [Fact]
  public async Task SetNewsSourceEnabled_checks_its_arguments_before_anything_is_sent()
  {
    var badKind = await Assert.ThrowsAsync<McpException>(() => Tools.SetNewsSourceEnabled("site", "cnbc", false));
    var badId = await Assert.ThrowsAsync<McpException>(() => Tools.SetNewsSourceEnabled("feed", "../admin", false));

    Assert.StartsWith("kind must be one of: feed, backfillSite", badKind.Message);
    Assert.StartsWith("id must be 3 to 64", badId.Message);
    Assert.Empty(_finApi.Puts);
  }

  [Theory]
  [InlineData("feed", "fed_press", "sources/feeds/fed_press")]
  [InlineData("Feed", " yahoo_t_True ", "sources/feeds/yahoo_t_True")]
  [InlineData("backfillSite", "fool", "sources/backfill-sites/fool")]
  public async Task DeleteNewsSource_keeps_the_articles_unless_told_otherwise(string kind, string id, string path)
  {
    await Tools.DeleteNewsSource(kind, id);

    var sent = Assert.Single(_finApi.Deletes);
    Assert.Equal(path, sent.Path);
    Assert.Null(sent.Query);
  }

  [Fact]
  public async Task DeleteNewsSource_asks_for_the_articles_to_go_only_when_deleteArticles_is_true()
  {
    _finApi.JsonToReturn = """{"kind":"feed","id":"fool_news","done":false,"articles_removed":4000,"articles_remaining":41923}""";

    var answer = await Tools.DeleteNewsSource("feed", "fool_news", deleteArticles: true);

    var sent = Assert.Single(_finApi.Deletes);
    Assert.Equal("sources/feeds/fool_news", sent.Path);
    Assert.Equal("true", Assert.Single(sent.Query!).Value);
    Assert.Equal("articles", sent.Query!.Keys.Single());
    Assert.Equal(_finApi.JsonToReturn, answer);
  }

  [Fact]
  public async Task DeleteNewsSource_checks_its_arguments_before_anything_is_sent()
  {
    var badKind = await Assert.ThrowsAsync<McpException>(() => Tools.DeleteNewsSource("site", "cnbc", true));
    var badId = await Assert.ThrowsAsync<McpException>(() => Tools.DeleteNewsSource("feed", "../admin", true));

    Assert.StartsWith("kind must be one of: feed, backfillSite", badKind.Message);
    Assert.StartsWith("id must be 3 to 64", badId.Message);
    Assert.Empty(_finApi.Deletes);
  }

  [Fact]
  public async Task DeleteNewsSource_says_whether_anything_may_have_been_removed_when_it_fails()
  {
    _finApi.DeleteFailure = new TivCallFailedException("trackItsValue refused this request: The feed 'fool_news' has 45923 collected articles.", 409, "financial news API", "ref12345");
    var refused = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.DeleteNewsSource("feed", "fool_news"));
    _finApi.DeleteFailure = new TivCallFailedException("No answer.", 0, "financial news API", "ref12345");
    var unknown = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.DeleteNewsSource("feed", "fool_news", true));

    Assert.Equal("Deleting the source failed. trackItsValue refused this request: The feed 'fool_news' has 45923 collected articles. Nothing was deleted.", refused.Message);
    Assert.Equal("Deleting the source failed. No answer. Some of it may have been removed. Check with list_news_sources, and call again to carry on: repeating is safe.", unknown.Message);
  }

  // ---- Changing a source's options ----

  [Fact]
  public async Task UpdateNewsFeed_sends_only_what_was_given_in_the_registrys_names()
  {
    await Tools.UpdateNewsFeed(" yahoo_t_BRK-B ", pollMinutes: 60, topics: [" rates ", "rates", "macro"], ticker: "brk-b", termsUrl: "https://example.com/terms");

    var sent = Assert.Single(_finApi.Patches);
    Assert.Equal("sources/feeds/yahoo_t_BRK-B", sent.Path);
    Assert.Equal("""{"poll_minutes":60,"topics":["rates","macro"],"ticker":"BRK-B","terms_url":"https://example.com/terms"}""", sent.Body);
  }

  [Fact]
  public async Task UpdateNewsFeed_can_change_the_address_and_mode_and_empty_an_option()
  {
    await Tools.UpdateNewsFeed("fed_press", name: " Fed press releases ", url: "https://example.com/news-sitemap.xml", mode: "news_sitemap", clear: ["parser", "TermsUrl"]);

    Assert.Equal("""{"name":"Fed press releases","url":"https://example.com/news-sitemap.xml","mode":"news_sitemap","parser":null,"terms_url":null}""", Assert.Single(_finApi.Patches).Body);
  }

  [Fact]
  public async Task UpdateNewsFeed_checks_its_arguments_before_anything_is_sent()
  {
    var nothing = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("fed_press"));
    var badId = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("../admin", pollMinutes: 60));
    var badMode = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("fed_press", mode: "telepathy"));
    var badPoll = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("fed_press", pollMinutes: 1));
    var badUrl = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("fed_press", url: "ftp://example.com/feed"));
    var badClear = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("fed_press", clear: ["name"]));
    var both = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsFeed("fed_press", parser: "zerohedge", clear: ["parser"]));

    Assert.StartsWith("Nothing to change", nothing.Message);
    Assert.StartsWith("id must be 3 to 64", badId.Message);
    Assert.StartsWith("mode must be one of", badMode.Message);
    Assert.Contains("pollMinutes", badPoll.Message);
    Assert.StartsWith("url must be a full web address", badUrl.Message);
    Assert.Equal("clear can only name: parser, topics, ticker, terms, termsUrl. 'name' cannot be emptied.", badClear.Message);
    Assert.Equal("'parser' is given a new value and named in clear. Do one or the other.", both.Message);
    Assert.Empty(_finApi.Patches);
  }

  [Fact]
  public async Task UpdateNewsBackfillSite_sends_only_what_was_given_and_emptying_the_sitemaps_sends_none()
  {
    await Tools.UpdateNewsBackfillSite("cnbc", urlPattern: @"cnbc\.com/20\d\d/", minWords: 150, clear: ["sitemaps", "childKeep"]);

    var sent = Assert.Single(_finApi.Patches);
    Assert.Equal("sources/backfill-sites/cnbc", sent.Path);
    Assert.Equal("""{"url_pattern":"cnbc\\.com/20\\d\\d/","min_words":150,"sitemaps":[],"child_keep":null}""", sent.Body);
  }

  [Fact]
  public async Task UpdateNewsBackfillSite_checks_its_arguments_before_anything_is_sent()
  {
    var nothing = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsBackfillSite("cnbc"));
    var badWords = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsBackfillSite("cnbc", minWords: -1));
    var badSitemap = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsBackfillSite("cnbc", sitemaps: ["https://www.cnbc.com/sitemap.xml", "nope"]));
    var badClear = await Assert.ThrowsAsync<McpException>(() => Tools.UpdateNewsBackfillSite("cnbc", clear: ["urlPattern"]));

    Assert.StartsWith("Nothing to change", nothing.Message);
    Assert.Contains("minWords", badWords.Message);
    Assert.StartsWith("sitemaps entry 2 must be a full web address", badSitemap.Message);
    Assert.StartsWith("clear can only name: sitemaps, childKeep.", badClear.Message);
    Assert.Empty(_finApi.Patches);
  }

  [Fact]
  public async Task A_change_that_fails_says_whether_anything_changed()
  {
    _finApi.PatchFailure = new TivCallFailedException("trackItsValue refused this request: That address is already collected by the feed 'ecb_press'.", 409, "financial news API", "ref12345");
    var refused = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.UpdateNewsFeed("fed_press", url: "https://www.ecb.europa.eu/rss/press.html"));
    _finApi.PatchFailure = new TivCallFailedException("No answer.", 0, "financial news API", "ref12345");
    var unknown = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.UpdateNewsBackfillSite("cnbc", minWords: 10));

    Assert.EndsWith("Nothing was changed.", refused.Message);
    Assert.StartsWith("Changing the source failed.", refused.Message);
    Assert.EndsWith("It may or may not have been changed. Check with list_news_sources; repeating the call is safe.", unknown.Message);
  }

  // ---- Running a backfill ----

  [Fact]
  public async Task RunNewsBackfill_is_one_post_with_the_days()
  {
    await Tools.RunNewsBackfill(" cnbc ", " 2026-11-01 ", "2026-12-01");

    var sent = Assert.Single(_finApi.Posts);
    Assert.Equal("sources/backfill-sites/cnbc/runs", sent.Path);
    Assert.Equal("""{"since":"2026-11-01","until":"2026-12-01"}""", sent.Body);
  }

  [Theory]
  [InlineData("2026-12-01", "2026-12-01", "since must be a day before until.")]
  [InlineData("2026-12-02", "2026-12-01", "since must be a day before until.")]
  [InlineData("2025-01-01", "2026-12-01", "At most 366 days in one backfill.")]
  [InlineData("last week", "2026-12-01", "since must be a day written as YYYY-MM-DD")]
  [InlineData("2026-12-01", "12/08/2026", "until must be a day written as YYYY-MM-DD")]
  public async Task RunNewsBackfill_refuses_days_that_make_no_sense_before_anything_is_sent(string since, string until, string expected)
  {
    var error = await Assert.ThrowsAsync<McpException>(() => Tools.RunNewsBackfill("cnbc", since, until));

    Assert.StartsWith(expected, error.Message);
    Assert.Empty(_finApi.Posts);
  }

  [Fact]
  public async Task A_backfill_that_could_not_be_asked_for_says_whether_one_started()
  {
    _finApi.PostFailure = new TivCallFailedException("trackItsValue refused this request: A backfill of 'cnbc' is already running.", 409, "financial news API", "ref12345");
    var refused = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.RunNewsBackfill("cnbc", "2026-11-01", "2026-12-01"));
    _finApi.PostFailure = new TivCallFailedException("No answer.", 0, "financial news API", "ref12345");
    var unknown = await Assert.ThrowsAsync<TivCallFailedException>(() => Tools.RunNewsBackfill("cnbc", "2026-11-01", "2026-12-01"));

    Assert.StartsWith("Asking for the backfill failed.", refused.Message);
    Assert.EndsWith("No backfill was started.", refused.Message);
    Assert.EndsWith("Check with get_news_backfill_status before retrying.", unknown.Message);
  }

  [Fact]
  public async Task GetNewsBackfillStatus_is_one_read_of_the_sites_runs()
  {
    _finApi.JsonToReturn = """{"site":"cnbc","runs":[],"addresses_waiting":0,"queue":{}}""";

    var answer = await Tools.GetNewsBackfillStatus(" cnbc ");

    Assert.Equal("sources/backfill-sites/cnbc/runs", Assert.Single(_finApi.Gets).Path);
    Assert.Equal(_finApi.JsonToReturn, answer);
    await Assert.ThrowsAsync<McpException>(() => Tools.GetNewsBackfillStatus("../x"));
  }
}
