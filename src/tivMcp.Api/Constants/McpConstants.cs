namespace tivMcp.Api.Constants;

/// <summary>
/// Route constants for the MCP server.
/// </summary>
public class McpConstants
{
  /// <summary>
  /// The Streamable HTTP endpoint that MCP clients connect to.
  /// </summary>
  public const string McpPath = "/mcp";

  /// <summary>
  /// The unauthenticated health probe used by the container orchestrator.
  /// </summary>
  public const string HealthPath = "/health";

  /// <summary>
  /// Glama Connectors' ownership claim for this server's listing. Glama looks for it under the MCP
  /// endpoint's own path, so it sits below <see cref="McpPath"/> rather than at the host root.
  /// </summary>
  public const string GlamaClaimPath = McpPath + "/.well-known/glama.json";

  /// <summary>
  /// The claim document served at <see cref="GlamaClaimPath"/>. It is public by design: it only
  /// proves to Glama that whoever runs this server controls the listing.
  /// </summary>
  public const string GlamaClaimJson = """
    {
      "$schema": "https://glama.ai/mcp/schemas/connector.json",
      "claim": "glama_claim_2htd0CSc79sZrGilIqX9irI2bmmKUaaG"
    }
    """;

}
