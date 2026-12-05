namespace tivMcp.Api.Constants;

/// <summary>
/// The OAuth scopes the MCP server advertises. The data scopes are consent for the assistant,
/// granted by the user at sign-in; the trackItsValue API remains the place where they are enforced.
/// </summary>
public class McpScopes
{
  /// <summary>
  /// Lets an assistant read the user's data.
  /// </summary>
  public const string DataRead = "data:read";

  /// <summary>
  /// Lets an assistant change the user's data.
  /// </summary>
  public const string DataWrite = "data:write";

  /// <summary>
  /// Asks the authorization server for a refresh token, so the assistant stays signed in after its
  /// access token expires. It gives no access to data. The assistant exchanges the refresh token
  /// with the authorization server directly; it never reaches this server.
  /// </summary>
  /// <remarks>
  /// The MCP specification (2026-07-28) says a server SHOULD NOT publish this scope and leaves it
  /// to the client to add when the authorization server's own metadata lists it. It is published
  /// anyway: assistants that follow the earlier scope rules request exactly the scopes published
  /// here, and Auth0 issues a refresh token only when this scope is requested. The rule protects
  /// against authorization servers that do not know the scope; Auth0, the only one this server
  /// names, lists it in its own metadata.
  /// </remarks>
  public const string OfflineAccess = "offline_access";

  /// <summary>
  /// Every scope, in the order published in the protected resource metadata.
  /// </summary>
  public static readonly string[] All = [DataRead, DataWrite, OfflineAccess];
}
