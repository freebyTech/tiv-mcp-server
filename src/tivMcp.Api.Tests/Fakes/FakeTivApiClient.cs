using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tests.Fakes;

/// <summary>
/// Stands in for the API client when a test is about a tool's own job: checking its arguments and
/// choosing the path and query to ask for.
/// </summary>
internal sealed class FakeTivApiClient : ITivApiClient
{
  public string JsonToReturn { get; set; } = "{}";

  /// <summary>Answers for particular paths; any other path gets <see cref="JsonToReturn"/>.</summary>
  public Dictionary<string, string> JsonByPath { get; } = [];

  public List<(string Path, string Body)> Puts { get; } = [];

  public List<(string Path, string Body)> Posts { get; } = [];

  public List<(string Path, string Body)> Patches { get; } = [];

  /// <summary>When set, every PATCH fails with this error.</summary>
  public Exception? PatchFailure { get; set; }

  public List<(string Path, string Body)> Deletes { get; } = [];

  public List<(string Path, IReadOnlyDictionary<string, string>? Query)> Calls { get; } = [];

  /// <summary>Paths whose GET fails with the given error instead of answering.</summary>
  public Dictionary<string, Exception> GetFailures { get; } = [];

  /// <summary>When set, every PUT fails with this error.</summary>
  public Exception? PutFailure { get; set; }

  /// <summary>When set, every POST fails with this error.</summary>
  public Exception? PostFailure { get; set; }

  public Task<string> GetJsonAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    lock (Calls)
    {
      Calls.Add((path, query));
    }
    if (GetFailures.TryGetValue(path, out var failure))
    {
      return Task.FromException<string>(failure);
    }
    return Task.FromResult(JsonByPath.GetValueOrDefault(path, JsonToReturn));
  }

  public Task<string> PatchJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Patches.Add((path, jsonBody));
    return PatchFailure != null ? Task.FromException<string>(PatchFailure) : Task.FromResult(JsonToReturn);
  }

  public Task<string> PutJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Puts.Add((path, jsonBody));
    if (PutFailure != null)
    {
      return Task.FromException<string>(PutFailure);
    }
    return Task.FromResult(jsonBody);
  }

  public Task<string> PostJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Posts.Add((path, jsonBody));
    if (PostFailure != null)
    {
      return Task.FromException<string>(PostFailure);
    }
    return Task.FromResult(JsonByPath.GetValueOrDefault(path, JsonToReturn));
  }

  public Task<string> DeleteJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Deletes.Add((path, jsonBody));
    return Task.FromResult(JsonToReturn);
  }

  /// <summary>The access tokens given to the calls that name their own, in order.</summary>
  public List<string> Tokens { get; } = [];

  public Task<string> GetJsonWithTokenAsync(string accessToken, string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    Tokens.Add(accessToken);
    return GetJsonAsync(path, query, cancellationToken);
  }

  public Task<string> PostJsonWithTokenAsync(string accessToken, string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    Tokens.Add(accessToken);
    return PostJsonAsync(path, jsonBody, cancellationToken);
  }
}
