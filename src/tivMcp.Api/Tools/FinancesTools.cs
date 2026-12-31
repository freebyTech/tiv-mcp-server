using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// Finance Sharing for assistants. A person can be invited into someone else's Finances (their
/// budgets, accounts and holdings) as a co-editor or a viewer. An assistant works in its user's own
/// Finances until the user tells it otherwise; the choice is stored by the trackItsValue API and
/// honoured for every tool call until it is changed, and quietly dropped if the membership ends.
/// </summary>
[McpServerToolType]
public sealed class FinancesTools
{
  private const string MembershipsPath = "finances/memberships";
  private const string AssistantPath = "finances/assistant";

  private readonly ITivApiClient _tivApi;

  public FinancesTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  [McpServerTool(Name = "list_finances", Title = "List the Finances the User Can Work In", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "List the Finances (budgets, accounts and holdings) the signed-in user can work in: their own, and each one another person has shared with them, with the owner's name, the user's role there (co-editor or viewer) and whether it is accepted or still an open invitation. "
      + "Also says where this assistant currently works (workingIn). Every other tool reads and changes the Finances the assistant works in; use use_finances to change it."
  )]
  public async Task<string> ListFinances(CancellationToken cancellationToken = default)
  {
    var memberships = JsonNode.Parse(await _tivApi.GetJsonAsync(MembershipsPath, cancellationToken: cancellationToken)) as JsonObject;
    var current = JsonNode.Parse(await _tivApi.GetJsonAsync(AssistantPath, cancellationToken: cancellationToken)) as JsonObject;

    var list = new JsonArray();
    foreach (var node in memberships?["memberships"] as JsonArray ?? new JsonArray())
    {
      if (node is not JsonObject m) continue;
      list.Add(new JsonObject
      {
        ["ownerId"] = m["ownerId"]?.DeepClone(),
        ["title"] = m["title"]?.DeepClone(),
        ["ownerDisplayName"] = m["ownerDisplayName"]?.DeepClone(),
        ["role"] = m["role"]?.DeepClone(),
        ["status"] = m["status"]?.DeepClone(),
      });
    }

    var result = new JsonObject
    {
      ["workingIn"] = current?.DeepClone() ?? new JsonObject { ["ownerId"] = null, ["title"] = "My Finances", ["role"] = "owner" },
      ["myFinances"] = new JsonObject { ["ownerId"] = null, ["title"] = "My Finances", ["role"] = "owner" },
      ["sharedWithMe"] = list,
    };
    return result.ToJsonString(new JsonSerializerOptions { WriteIndented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
  }

  [McpServerTool(Name = "use_finances", Title = "Choose the Finances This Assistant Works In", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Choose where this assistant works from now on: the user's own Finances, or a Finances another person has shared with them and they have accepted. "
      + "Give the owner's id or the title or owner's name as list_finances shows them, or 'mine' to go back to the user's own Finances. "
      + "The choice is remembered across conversations until it is changed, and every tool then reads and changes that Finances: "
      + "as a viewer every change is refused; as a co-editor changes are saved to the owner's data under the user's name. "
      + "Confirm with the user before switching, and say where the assistant works when you report what you did."
  )]
  public async Task<string> UseFinances(
    [Description("The owner's id, the title (for example \"Sarah's Finances\"), the owner's name as shown by list_finances, or 'mine' for the user's own Finances.")] string finances,
    CancellationToken cancellationToken = default
  )
  {
    var wanted = (finances ?? string.Empty).Trim();
    if (wanted.Length == 0) throw new McpException("Say which Finances: an owner id, a title, an owner's name, or 'mine'.");

    string? ownerId = null;
    if (!IsMine(wanted))
    {
      var memberships = JsonNode.Parse(await _tivApi.GetJsonAsync(MembershipsPath, cancellationToken: cancellationToken)) as JsonObject;
      var accepted = (memberships?["memberships"] as JsonArray ?? new JsonArray())
        .OfType<JsonObject>()
        .Where(m => string.Equals(m["status"]?.GetValue<string>(), "accepted", StringComparison.OrdinalIgnoreCase))
        .ToList();
      var match = accepted.FirstOrDefault(m => Matches(m, wanted));
      if (match == null)
      {
        var names = string.Join(", ", accepted.Select(m => m["title"]?.GetValue<string>()).Where(t => !string.IsNullOrEmpty(t)));
        throw new McpException(names.Length == 0
          ? "Nobody has shared their Finances with this user, or no invitation has been accepted yet. Invitations are accepted on the trackItsValue website."
          : $"No accepted Finances matches '{wanted}'. The user can work in: {names}, or 'mine'.");
      }
      ownerId = match["ownerId"]?.GetValue<string>();
    }

    var body = new JsonObject { ["ownerId"] = ownerId }.ToJsonString();
    return await _tivApi.PutJsonAsync(AssistantPath, body, cancellationToken);
  }

  private static bool IsMine(string wanted)
  {
    return wanted.Equals("mine", StringComparison.OrdinalIgnoreCase)
      || wanted.Equals("my", StringComparison.OrdinalIgnoreCase)
      || wanted.Equals("my finances", StringComparison.OrdinalIgnoreCase)
      || wanted.Equals("own", StringComparison.OrdinalIgnoreCase)
      || wanted.Equals("home", StringComparison.OrdinalIgnoreCase);
  }

  private static bool Matches(JsonObject membership, string wanted)
  {
    foreach (var key in new[] { "ownerId", "title", "ownerDisplayName" })
    {
      var value = membership[key]?.GetValue<string>();
      if (!string.IsNullOrEmpty(value) && value.Equals(wanted, StringComparison.OrdinalIgnoreCase)) return true;
    }
    return false;
  }
}
