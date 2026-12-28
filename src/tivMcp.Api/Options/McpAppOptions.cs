namespace tivMcp.Api.Options;

/// <summary>
/// Class representing the MCP App Options environment variables used by the MCP server.
/// </summary>
public class McpAppOptions
{
  /// <summary>
  /// The configuration section these options are bound from.
  /// </summary>
  public const string SectionName = "MCPAPP";

  /// <summary>
  /// The base URL of the trackItsValue API that every tool call is passed through to, pulled from
  /// the environment variable MCPAPP__TIVAPIBASEURL.
  /// </summary>
  public string TivApiBaseUrl { get; set; }

  /// <summary>
  /// The base URL of the trackItsValue agent API, which turns the API's full budget and account
  /// JSON into the compact form an assistant reads, pulled from the environment variable
  /// MCPAPP__TIVAGENTAPIBASEURL.
  /// </summary>
  public string TivAgentApiBaseUrl { get; set; }

  /// <summary>
  /// The base URL of the trackItsValue financial news API, pulled from the environment variable
  /// MCPAPP__TIVFINAPIBASEURL. Optional: the tools that manage the news sources are only offered
  /// where it is set, which should be only where that API accepts the tokens this server does.
  /// </summary>
  public string TivFinApiBaseUrl { get; set; }

  /// <summary>
  /// Whether tool calls count against the user's monthly assistant allowance, pulled from the
  /// environment variable MCPAPP__METERTOOLCALLS. True unless set to false. The copy that only the
  /// in-app financial advisor reaches sets it to false: there one question is already counted
  /// against the advisor's own allowance, and the several tool calls it takes should not also
  /// use up the allowance meant for the user's own assistant.
  /// </summary>
  public bool MeterToolCalls { get; set; } = true;

  /// <summary>
  /// Whether the financial news API is configured, and so whether its tools are offered.
  /// </summary>
  public bool HasFinApi() => !string.IsNullOrWhiteSpace(TivFinApiBaseUrl);

  /// <summary>
  /// The Authority for the Security Token Service, pulled from the environment variable
  /// MCPAPP__STSAUTHORITY.
  /// </summary>
  public string StsAuthority { get; set; }

  /// <summary>
  /// The audience incoming tokens must be issued for, pulled from the environment variable
  /// MCPAPP__STSAUDIENCE. This is the MCP server's own public URL (including the /mcp path),
  /// registered with the authorization server as an API identifier. It is also published as the
  /// resource in the OAuth protected resource metadata, so assistants request tokens for it.
  /// </summary>
  public string StsAudience { get; set; }

  /// <summary>
  /// Further audiences whose tokens are accepted, separated by commas, pulled from the environment
  /// variable MCPAPP__STSADDITIONALAUDIENCES. Empty by default: only tokens issued for this server
  /// are accepted. Set it only to audiences the trackItsValue API itself accepts, for a first-party
  /// service that calls the tools for a user who signed in to the website (their token was issued
  /// for the API, and this server only ever passes it on to that API).
  /// </summary>
  public string StsAdditionalAudiences { get; set; }

  /// <summary>
  /// <see cref="StsAdditionalAudiences"/> as a list, without blanks or repeats.
  /// </summary>
  public IReadOnlyList<string> AdditionalAudiences()
  {
    return (StsAdditionalAudiences ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
  }
}
