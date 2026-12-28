namespace tivMcp.Api.Services.Interfaces;

/// <summary>
/// The only way tools reach the trackItsValue financial news API. Every call is made as the
/// signed-in user, and every failure is turned into an error that is safe and clear enough to
/// show the user. That API decides who may do what (its administration routes are for
/// administrators only).
/// </summary>
public interface ITivFinApiClient
{
  /// <summary>
  /// Sends a GET and returns the response body exactly as the API wrote it.
  /// </summary>
  /// <param name="path">The path below the API base URL, for example "sources".</param>
  /// <param name="query">Optional query string parameters.</param>
  /// <param name="cancellationToken">Cancels the call.</param>
  Task<string> GetJsonAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default);

  /// <summary>
  /// Sends a POST with a JSON body and returns the response body exactly as the API wrote it.
  /// </summary>
  Task<string> PostJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default);

  /// <summary>
  /// Sends a PUT with a JSON body and returns the response body exactly as the API wrote it.
  /// </summary>
  Task<string> PutJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default);

  /// <summary>
  /// Sends a PATCH with a JSON body and returns the response body exactly as the API wrote it.
  /// </summary>
  Task<string> PatchJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default);

  /// <summary>
  /// Sends a DELETE and returns the response body exactly as the API wrote it.
  /// </summary>
  Task<string> DeleteAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default);
}
