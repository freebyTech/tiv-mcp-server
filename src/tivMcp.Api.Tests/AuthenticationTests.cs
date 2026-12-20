using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.Tokens;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// The server is an OAuth protected resource: every MCP request needs a token issued by the
/// configured authority FOR THIS SERVER, and an assistant with no token must be told where to get
/// one. These run the real pipeline end to end on an in-memory server.
/// </summary>
public class AuthenticationTests
{
  private const string InitializeRequest = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"tests","version":"1"}}}""";

  private static HttpRequestMessage McpInitialize(string? token = null)
  {
    var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(InitializeRequest, Encoding.UTF8, "application/json") };
    request.Headers.Accept.ParseAdd("application/json");
    request.Headers.Accept.ParseAdd("text/event-stream");
    if (token != null)
    {
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
    return request;
  }

  [Fact]
  public async Task Health_probe_needs_no_token()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.GetAsync("/health");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Fact]
  public async Task Mcp_request_without_a_token_is_challenged_with_the_metadata_location()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize());

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    var challenge = response.Headers.WwwAuthenticate.ToString();
    Assert.StartsWith("Bearer", challenge);
    Assert.Contains("resource_metadata=", challenge);
    Assert.Contains("/.well-known/oauth-protected-resource", challenge);
  }

  [Fact]
  public async Task Challenge_behind_a_tls_terminating_proxy_points_at_https()
  {
    // In the cluster the ingress ends TLS and calls the server over plain http, saying so in
    // X-Forwarded-Proto. The metadata location handed to the assistant must be the https one.
    await using var host = await McpTestHost.StartAsync();
    var request = McpInitialize();
    request.Headers.Add("X-Forwarded-Proto", "https");

    var response = await host.Client.SendAsync(request);

    var metadataUrl = Regex.Match(response.Headers.WwwAuthenticate.ToString(), "resource_metadata=\"([^\"]+)\"").Groups[1].Value;
    Assert.StartsWith("https://", metadataUrl);
  }

  [Fact]
  public async Task Forwarded_host_is_not_trusted()
  {
    // Only the scheme is taken from forwarded headers; a caller cannot make the server point
    // assistants at another host.
    await using var host = await McpTestHost.StartAsync();
    var request = McpInitialize();
    request.Headers.Add("X-Forwarded-Host", "evil.example.test");

    var response = await host.Client.SendAsync(request);

    Assert.DoesNotContain("evil.example.test", response.Headers.WwwAuthenticate.ToString());
  }

  [Fact]
  public async Task Protected_resource_metadata_names_this_server_the_authority_and_the_scopes()
  {
    await using var host = await McpTestHost.StartAsync();

    // Follow the pointer exactly as an assistant would: from the 401 challenge to the document.
    var challenged = await host.Client.SendAsync(McpInitialize());
    var metadataUrl = Regex.Match(challenged.Headers.WwwAuthenticate.ToString(), "resource_metadata=\"([^\"]+)\"").Groups[1].Value;
    Assert.NotEqual(string.Empty, metadataUrl);

    var response = await host.Client.GetAsync(new Uri(metadataUrl).PathAndQuery);

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    var root = document.RootElement;
    Assert.Equal(McpTestHost.Audience, root.GetProperty("resource").GetString());
    Assert.Equal([McpTestHost.Authority], root.GetProperty("authorization_servers").EnumerateArray().Select(e => e.GetString()));
    // offline_access is what makes Auth0 issue a refresh token, which keeps the assistant signed in
    // after its access token expires.
    Assert.Equal(["data:read", "data:write", "offline_access"], root.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString()));
  }

  [Fact]
  public async Task Protected_resource_metadata_at_the_root_location_is_the_same_document()
  {
    // Assistants that look for the metadata at the well-known root, instead of following the
    // challenge, must be told the same, including that they may ask for a refresh token.
    await using var host = await McpTestHost.StartAsync();

    var atResourcePath = await host.Client.GetStringAsync("/.well-known/oauth-protected-resource/mcp");
    var atRoot = await host.Client.GetStringAsync("/.well-known/oauth-protected-resource");

    Assert.Equal(atResourcePath, atRoot);
    Assert.Contains("\"offline_access\"", atRoot);
  }

  [Fact]
  public async Task Challenge_names_no_scope_so_assistants_request_the_published_scopes()
  {
    // An assistant requests the scope named in the challenge when there is one, and only otherwise
    // every scope in the metadata. A scope here would replace the published list, drop
    // offline_access, and with it the refresh token.
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize());

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    Assert.DoesNotContain("scope=", response.Headers.WwwAuthenticate.ToString());
  }

  [Theory]
  [InlineData("GET", "/.well-known/oauth-authorization-server")]
  [InlineData("GET", "/.well-known/openid-configuration")]
  [InlineData("GET", "/authorize")]
  [InlineData("POST", "/token")]
  [InlineData("POST", "/oauth/token")]
  [InlineData("POST", "/register")]
  public async Task Server_is_not_an_authorization_server(string method, string path)
  {
    // Sign-in, refresh and client registration all happen at the authorization server named in the
    // metadata, so a refresh token never reaches this server and cannot be logged, kept or replayed
    // here. Rotation is between the assistant and the authorization server alone.
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Token_issued_for_this_server_is_accepted()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken()));

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Contains("\"serverInfo\"", await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task Token_issued_for_another_audience_is_rejected()
  {
    // The core audience-binding rule: a perfectly valid token from the same authority, but issued
    // for a different API (for example the trackItsValue API itself), must not open this server.
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(audience: "some-other-api")));

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }

  [Fact]
  public async Task Token_for_an_additional_audience_is_accepted_only_when_that_audience_is_configured()
  {
    // Off by default (the test above). A deployment may name further audiences, for a first-party
    // service that calls the tools with the token a user got by signing in to the website.
    var settings = new Dictionary<string, string?> { ["MCPAPP:STSADDITIONALAUDIENCES"] = " the-api , another-api " };
    await using var host = await McpTestHost.StartAsync(settings: settings);

    var forTheApi = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(audience: "the-api")));
    var forThisServer = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken()));
    var forSomethingElse = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(audience: "some-other-api")));

    Assert.Equal(HttpStatusCode.OK, forTheApi.StatusCode);
    Assert.Equal(HttpStatusCode.OK, forThisServer.StatusCode);
    Assert.Equal(HttpStatusCode.Unauthorized, forSomethingElse.StatusCode);
  }

  [Fact]
  public async Task Additional_audiences_do_not_change_what_assistants_are_told_to_ask_for()
  {
    var settings = new Dictionary<string, string?> { ["MCPAPP:STSADDITIONALAUDIENCES"] = "the-api" };
    await using var host = await McpTestHost.StartAsync(settings: settings);

    var response = await host.Client.GetAsync("/.well-known/oauth-protected-resource");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    var body = await response.Content.ReadAsStringAsync();
    Assert.Contains(McpTestHost.Audience, body);
    Assert.DoesNotContain("the-api", body);
  }

  [Fact]
  public async Task Token_from_another_issuer_is_rejected()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(issuer: "https://someone-else.example.test/")));

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }

  [Fact]
  public async Task Expired_token_is_challenged_so_the_assistant_can_refresh_it()
  {
    // The 401 is what tells an assistant to use its refresh token: it gets a new access token from
    // the authorization server and retries, and the user is not asked to sign in again.
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(expires: DateTime.UtcNow.AddMinutes(-30))));

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    var challenge = response.Headers.WwwAuthenticate.ToString();
    Assert.StartsWith("Bearer", challenge);
    Assert.Contains("resource_metadata=", challenge);
  }

  [Fact]
  public async Task Token_that_expired_within_the_clock_skew_is_still_accepted()
  {
    // Lifetime checks allow the JWT handler's default five minutes of clock skew between this
    // server and the authorization server, so an assistant that refreshes on the first 401 (or
    // just before expiry) is never cut off early.
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(expires: DateTime.UtcNow.AddMinutes(-1))));

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Fact]
  public async Task Rejected_tokens_are_never_written_to_the_log()
  {
    // Tokens are credentials. A token that fails validation is logged as a failure with its reason,
    // whichever check it failed, but no part of the token itself reaches the log.
    var logs = new RecordingLoggerProvider();
    await using var host = await McpTestHost.StartAsync(logs: logs);
    string[] tokens =
    [
      McpTestHost.CreateToken(expires: DateTime.UtcNow.AddMinutes(-30)),
      McpTestHost.CreateToken(audience: "some-other-api"),
      McpTestHost.CreateToken(signingKey: new RsaSecurityKey(RSA.Create(2048)) { KeyId = "test-key" }),
    ];

    foreach (var token in tokens)
    {
      var response = await host.Client.SendAsync(McpInitialize(token));
      Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    Assert.Contains(logs.Entries, entry => entry.Contains(nameof(SecurityTokenExpiredException)));
    foreach (var token in tokens)
    {
      var claims = token.Split('.')[1];
      Assert.DoesNotContain(logs.Entries, entry => entry.Contains(claims));
    }
  }

  [Fact]
  public async Task Token_signed_with_an_unknown_key_is_rejected()
  {
    await using var host = await McpTestHost.StartAsync();
    var forgedKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "test-key" };

    var response = await host.Client.SendAsync(McpInitialize(McpTestHost.CreateToken(signingKey: forgedKey)));

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }
}
