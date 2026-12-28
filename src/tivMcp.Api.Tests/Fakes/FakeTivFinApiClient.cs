using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tests.Fakes;

/// <summary>
/// Stands in for the financial news API client when a test is about a tool's own job: checking
/// its arguments and choosing the path, query and body to send.
/// </summary>
internal sealed class FakeTivFinApiClient : ITivFinApiClient
{
  public string JsonToReturn { get; set; } = "{}";

  public List<(string Path, IReadOnlyDictionary<string, string>? Query)> Gets { get; } = [];

  public List<(string Path, string Body)> Posts { get; } = [];

  public List<(string Path, string Body)> Puts { get; } = [];

  public List<(string Path, string Body)> Patches { get; } = [];

  public List<(string Path, IReadOnlyDictionary<string, string>? Query)> Deletes { get; } = [];

  /// <summary>When set, every PATCH fails with this error.</summary>
  public Exception? PatchFailure { get; set; }

  /// <summary>When set, every DELETE fails with this error.</summary>
  public Exception? DeleteFailure { get; set; }

  /// <summary>When set, every POST fails with this error.</summary>
  public Exception? PostFailure { get; set; }

  public Task<string> GetJsonAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    Gets.Add((path, query));
    return Task.FromResult(JsonToReturn);
  }

  public Task<string> PostJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Posts.Add((path, jsonBody));
    return PostFailure != null ? Task.FromException<string>(PostFailure) : Task.FromResult(JsonToReturn);
  }

  public Task<string> PutJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Puts.Add((path, jsonBody));
    return Task.FromResult(JsonToReturn);
  }

  public Task<string> PatchJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Patches.Add((path, jsonBody));
    return PatchFailure != null ? Task.FromException<string>(PatchFailure) : Task.FromResult(JsonToReturn);
  }

  public Task<string> DeleteAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    Deletes.Add((path, query));
    return DeleteFailure != null ? Task.FromException<string>(DeleteFailure) : Task.FromResult(JsonToReturn);
  }
}
