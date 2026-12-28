using System.Diagnostics;
using freebyTech.Common.Profiling;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using RestSharp;
using tivMcp.Api.Authorization;
using tivMcp.Api.Options;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Services;

/// <summary>
/// Calls the trackItsValue financial news API as the signed-in user. It adds the user's token,
/// sends the request and hands back the body untouched; it holds no knowledge of news sources.
/// </summary>
public class TivFinApiClient : ITivFinApiClient
{
  /// <summary>
  /// The name of the HttpClient registration used for calls to the financial news API.
  /// </summary>
  public const string HttpClientName = "tivFinApi";

  private readonly RestClient _restClient;
  private readonly IUserTokenSource _userTokenSource;
  private readonly ICallReference _callReference;
  private readonly ILogger<TivFinApiClient> _logger;
  private readonly IProfilerService? _profiler;

  /// <summary>
  /// Constructor. When a profiler is given, each request's time is reported to it.
  /// </summary>
  public TivFinApiClient(
    IHttpClientFactory httpClientFactory,
    IOptions<McpAppOptions> mcpAppOptions,
    IUserTokenSource userTokenSource,
    ICallReference callReference,
    ILogger<TivFinApiClient> logger,
    IProfilerService? profiler = null
  )
  {
    _profiler = profiler;
    _userTokenSource = userTokenSource;
    _callReference = callReference;
    _logger = logger;
    _restClient = new RestClient(httpClientFactory.CreateClient(HttpClientName), new RestClientOptions(mcpAppOptions.Value.TivFinApiBaseUrl));
  }

  /// <inheritdoc />
  public Task<string> GetJsonAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    foreach (var parameter in query ?? new Dictionary<string, string>())
    {
      request.AddQueryParameter(parameter.Key, parameter.Value);
    }

    return SendAsync(request, Method.Get, path, cancellationToken);
  }

  /// <inheritdoc />
  public Task<string> PostJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return SendAsync(request, Method.Post, path, cancellationToken);
  }

  /// <inheritdoc />
  public Task<string> PutJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return SendAsync(request, Method.Put, path, cancellationToken);
  }

  /// <inheritdoc />
  public Task<string> PatchJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return SendAsync(request, Method.Patch, path, cancellationToken);
  }

  /// <inheritdoc />
  public Task<string> DeleteAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    foreach (var parameter in query ?? new Dictionary<string, string>())
    {
      request.AddQueryParameter(parameter.Key, parameter.Value);
    }

    return SendAsync(request, Method.Delete, path, cancellationToken);
  }

  private async Task<string> SendAsync(RestRequest request, Method method, string path, CancellationToken cancellationToken)
  {
    string token;
    try
    {
      token = _userTokenSource.GetApiAccessToken();
    }
    catch (UserTokenUnavailableException)
    {
      throw new McpException(TivApiErrorMapper.Describe(401, null));
    }

    request.Method = method;
    request.AddHeader("Authorization", $"Bearer {token}");
    request.AddHeader("Accept", "application/json");
    request.AddHeader(TivCallFailures.ReferenceHeader, _callReference.Value);

    var started = Stopwatch.GetTimestamp();
    var response =
      _profiler == null
        ? await _restClient.ExecuteAsync(request, cancellationToken)
        : await _profiler.MeasureAsync(CallProfiling.FinApiDebugId, CallProfiling.RequestLabel(_callReference.Value, method, path), () => _restClient.ExecuteAsync(request, cancellationToken));
    cancellationToken.ThrowIfCancellationRequested();

    if (!response.IsSuccessful)
    {
      throw TivCallFailures.Describe(_logger, TivCallFailures.FinApi, _callReference.Value, method, path, response, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    return response.Content ?? string.Empty;
  }
}
