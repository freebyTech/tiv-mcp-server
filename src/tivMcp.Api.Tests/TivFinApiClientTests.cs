using System.Net;
using ModelContextProtocol;
using tivMcp.Api.Authorization;
using tivMcp.Api.Options;
using tivMcp.Api.Services;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// The client for the financial news API: it must call the configured API as the signed-in user,
/// send what it is given, hand the answer back untouched, and turn every failure into a clear
/// tool error that passes that API's own reason on.
/// </summary>
public class TivFinApiClientTests
{
  private const string BaseUrl = "https://fin.example.test/fin";

  private sealed class FixedTokenSource(string? token) : IUserTokenSource
  {
    public string GetApiAccessToken() => token ?? throw new UserTokenUnavailableException("no caller");
  }

  private static TivFinApiClient Client(FakeTivApi finApi, string? token = "the-users-token") =>
    new(
      new FakeHttpClientFactory(finApi),
      Microsoft.Extensions.Options.Options.Create(new McpAppOptions { TivFinApiBaseUrl = BaseUrl }),
      new FixedTokenSource(token),
      new FixedCallReference(),
      new RecordingLogger<TivFinApiClient>()
    );

  [Fact]
  public async Task Get_calls_the_path_under_the_configured_base_url_with_its_query_as_the_signed_in_user()
  {
    var finApi = FakeTivApi.Returning("""{"feeds":[]}""");

    var answer = await Client(finApi, "abc.def.ghi").GetJsonAsync("sources", new Dictionary<string, string> { ["q"] = "fed & co", ["enabled"] = "true" });

    Assert.Equal(HttpMethod.Get, finApi.SingleRequest.Method);
    Assert.Equal("https://fin.example.test/fin/sources?q=fed%20%26%20co&enabled=true", finApi.SingleRequest.RequestUri!.AbsoluteUri);
    Assert.Equal("abc.def.ghi", finApi.SingleRequest.Headers.Authorization!.Parameter);
    Assert.Equal("""{"feeds":[]}""", answer);
  }

  [Fact]
  public async Task Delete_calls_the_path_with_its_query_as_the_signed_in_user()
  {
    var finApi = FakeTivApi.Returning("""{"done":true}""");

    var answer = await Client(finApi, "abc.def.ghi").DeleteAsync("sources/feeds/yahoo_t_True", new Dictionary<string, string> { ["articles"] = "true" });

    Assert.Equal(HttpMethod.Delete, finApi.SingleRequest.Method);
    Assert.Equal("https://fin.example.test/fin/sources/feeds/yahoo_t_True?articles=true", finApi.SingleRequest.RequestUri!.AbsoluteUri);
    Assert.Equal("abc.def.ghi", finApi.SingleRequest.Headers.Authorization!.Parameter);
    Assert.Equal("""{"done":true}""", answer);
  }

  [Theory]
  [InlineData("POST")]
  [InlineData("PUT")]
  public async Task Post_and_put_send_the_body_as_given_and_as_json(string method)
  {
    const string body = """{"id":"ecb_press","name":"café"}""";
    string? sent = null;
    string? contentType = null;
    var finApi = new FakeTivApi(request =>
    {
      sent = request.Content!.ReadAsStringAsync().Result;
      contentType = request.Content.Headers.ContentType?.MediaType;
      return FakeTivApi.Json("{}");
    });

    if (method == "POST")
    {
      await Client(finApi).PostJsonAsync("sources/feeds", body);
    }
    else
    {
      await Client(finApi).PutJsonAsync("sources/feeds/ecb_press/enabled", body);
    }

    Assert.Equal(method, finApi.SingleRequest.Method.Method);
    Assert.Equal(body, sent);
    Assert.Equal("application/json", contentType);
  }

  [Fact]
  public async Task A_call_with_no_signed_in_user_is_refused_before_anything_is_sent()
  {
    var finApi = FakeTivApi.Returning("{}");

    await Assert.ThrowsAsync<McpException>(() => Client(finApi, token: null).GetJsonAsync("sources"));

    Assert.Empty(finApi.Requests);
  }

  [Fact]
  public async Task A_refusal_passes_the_apis_reason_on()
  {
    var notAdmin = FakeTivApi.Returning("""{"detail":"This is open to administrators only."}""", HttpStatusCode.Forbidden);
    var clash = FakeTivApi.Returning("""{"detail":"A feed with the id 'ecb_press' already exists."}""", HttpStatusCode.Conflict);

    var refused = await Assert.ThrowsAsync<TivCallFailedException>(() => Client(notAdmin).GetJsonAsync("sources"));
    var exists = await Assert.ThrowsAsync<TivCallFailedException>(() => Client(clash).PostJsonAsync("sources/feeds", "{}"));

    Assert.Equal("trackItsValue refused this request: This is open to administrators only.", refused.Message);
    Assert.Equal(403, refused.StatusCode);
    Assert.Contains("A feed with the id 'ecb_press' already exists.", exists.Message);
    Assert.False(exists.OutcomeUnknown);
  }
}
