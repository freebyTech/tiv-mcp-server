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
/// Calls the trackItsValue API as the signed-in user. It adds the user's token, sends the request
/// and hands back the body untouched; it holds no knowledge of budgets or accounts.
/// </summary>
public class TivApiClient : ITivApiClient
{
  /// <summary>
  /// The name of the HttpClient registration used for calls to the trackItsValue API.
  /// </summary>
  public const string HttpClientName = "tivApi";

  private readonly RestClient _restClient;
  private readonly IUserTokenSource _userTokenSource;
  private readonly ICallReference _callReference;
  private readonly ILogger<TivApiClient> _logger;
  private readonly IProfilerService? _profiler;

  /// <summary>
  /// Constructor. When a profiler is given, each request's time is reported to it.
  /// </summary>
  public TivApiClient(
    IHttpClientFactory httpClientFactory,
    IOptions<McpAppOptions> mcpAppOptions,
    IUserTokenSource userTokenSource,
    ICallReference callReference,
    ILogger<TivApiClient> logger,
    IProfilerService? profiler = null
  )
  {
    _profiler = profiler;
    _userTokenSource = userTokenSource;
    _callReference = callReference;
    _logger = logger;
    _restClient = new RestClient(httpClientFactory.CreateClient(HttpClientName), new RestClientOptions(mcpAppOptions.Value.TivApiBaseUrl));
  }

  /// <inheritdoc />
  public Task<string> GetJsonAsync(string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    return ExecuteAsync(GetRequest(path, query), Method.Get, cancellationToken);
  }

  /// <inheritdoc />
  public Task<string> GetJsonWithTokenAsync(string accessToken, string path, IReadOnlyDictionary<string, string>? query = null, CancellationToken cancellationToken = default)
  {
    return ExecuteAsync(GetRequest(path, query), Method.Get, cancellationToken, accessToken);
  }

  /// <inheritdoc />
  public Task<string> PostJsonWithTokenAsync(string accessToken, string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return ExecuteAsync(request, Method.Post, cancellationToken, accessToken);
  }

  private static RestRequest GetRequest(string path, IReadOnlyDictionary<string, string>? query)
  {
    var request = new RestRequest(path);
    if (query != null)
    {
      foreach (var parameter in query)
      {
        request.AddQueryParameter(parameter.Key, parameter.Value);
      }
    }
    return request;
  }

  /// <inheritdoc />
  public async Task<string> PutJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return await ExecuteAsync(request, Method.Put, cancellationToken);
  }

  /// <inheritdoc />
  public async Task<string> PatchJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return await ExecuteAsync(request, Method.Patch, cancellationToken);
  }

  /// <inheritdoc />
  public async Task<string> PostJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return await ExecuteAsync(request, Method.Post, cancellationToken);
  }

  /// <inheritdoc />
  public async Task<string> DeleteJsonAsync(string path, string jsonBody, CancellationToken cancellationToken = default)
  {
    var request = new RestRequest(path);
    request.AddStringBody(jsonBody, ContentType.Json);

    return await ExecuteAsync(request, Method.Delete, cancellationToken);
  }

  private async Task<string> ExecuteAsync(RestRequest request, Method method, CancellationToken cancellationToken, string? accessToken = null)
  {
    string token;
    try
    {
      token = accessToken ?? _userTokenSource.GetApiAccessToken();
    }
    catch (UserTokenUnavailableException)
    {
      throw new McpException(TivApiErrorMapper.Describe(401, null));
    }

    request.AddHeader("Authorization", $"Bearer {token}");
    request.AddHeader("Accept", "application/json");
    request.AddHeader(TivCallFailures.ReferenceHeader, _callReference.Value);

    var started = Stopwatch.GetTimestamp();
    var response =
      _profiler == null
        ? await _restClient.ExecuteAsync(request, method, cancellationToken)
        : await _profiler.MeasureAsync(
          CallProfiling.BudgetApiDebugId,
          CallProfiling.RequestLabel(_callReference.Value, method, request.Resource),
          () => _restClient.ExecuteAsync(request, method, cancellationToken)
        );
    cancellationToken.ThrowIfCancellationRequested();

    if (!response.IsSuccessful)
    {
      throw TivCallFailures.Describe(_logger, TivCallFailures.BudgetApi, _callReference.Value, method, request.Resource, response, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    return response.Content ?? string.Empty;
  }
}
