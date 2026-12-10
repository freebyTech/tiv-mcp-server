using System.Security.Claims;
using freebyTech.Common.Metering;

namespace tivMcp.Api.Authorization;

/// <summary>
/// Tells the usage meter who the current tool call is for: the signed-in user (their subject claim)
/// and the access token to count their calls with at the trackItsValue API. The token comes from
/// <see cref="IUserTokenSource"/>, like every other token this server sends.
/// </summary>
public class McpUsageCaller : IUsageCallerAccessor
{
  private readonly IHttpContextAccessor _httpContextAccessor;
  private readonly IUserTokenSource _userTokenSource;

  /// <summary>
  /// Constructor.
  /// </summary>
  public McpUsageCaller(IHttpContextAccessor httpContextAccessor, IUserTokenSource userTokenSource)
  {
    _httpContextAccessor = httpContextAccessor;
    _userTokenSource = userTokenSource;
  }

  /// <inheritdoc />
  public UsageCaller? Current
  {
    get
    {
      var user = _httpContextAccessor.HttpContext?.User;
      var subject = user?.FindFirst("sub")?.Value ?? user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
      if (string.IsNullOrEmpty(subject))
      {
        return null;
      }

      try
      {
        return new UsageCaller(subject, _userTokenSource.GetApiAccessToken());
      }
      catch (UserTokenUnavailableException)
      {
        return null;
      }
    }
  }
}
