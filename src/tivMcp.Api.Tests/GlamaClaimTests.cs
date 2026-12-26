using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using tivMcp.Api.Tests.Fakes;

namespace tivMcp.Api.Tests;

/// <summary>
/// Glama Connectors verifies ownership of a listing by fetching a claim document with no
/// credentials, from <c>/.well-known/glama.json</c> under the MCP endpoint's own path. These run the
/// real pipeline end to end on an in-memory server.
/// </summary>
public class GlamaClaimTests
{
  [Fact]
  public async Task Glama_claim_is_served_as_json_without_a_token()
  {
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.GetAsync("/mcp/.well-known/glama.json");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    var root = document.RootElement;
    Assert.Equal("https://glama.ai/mcp/schemas/connector.json", root.GetProperty("$schema").GetString());
    Assert.Equal("glama_claim_2htd0CSc79sZrGilIqX9irI2bmmKUaaG", root.GetProperty("claim").GetString());
    Assert.Equal(2, root.EnumerateObject().Count());
  }

  [Fact]
  public async Task Glama_claim_is_served_even_when_the_caller_sends_a_token_the_server_rejects()
  {
    // A crawler may send a stale or unrelated bearer token. The claim is public, so that must not
    // turn the answer into a challenge.
    await using var host = await McpTestHost.StartAsync();
    var request = new HttpRequestMessage(HttpMethod.Get, "/mcp/.well-known/glama.json");
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", McpTestHost.CreateToken(audience: "some-other-api"));

    var response = await host.Client.SendAsync(request);

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Fact]
  public async Task Glama_claim_does_not_open_the_mcp_endpoint()
  {
    // Serving the claim under /mcp must leave the MCP endpoint itself protected.
    await using var host = await McpTestHost.StartAsync();

    var response = await host.Client.PostAsync("/mcp", new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}", System.Text.Encoding.UTF8, "application/json"));

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
  }
}
