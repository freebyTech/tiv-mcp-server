using ModelContextProtocol;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

public class FinancesToolsTests
{
  private const string Memberships = """
    {"userId":"me","displayName":"tom","memberships":[
      {"id":"m-1","ownerId":"OWNER-SARAH","ownerDisplayName":"Sarah","title":"Sarah's Finances","role":"co-editor","status":"accepted","invitedOn":"2026-12-01T00:00:00Z","ownerPrivileges":["asset-tracking-level-4"]},
      {"id":"m-2","ownerId":"owner-ola","ownerDisplayName":"Ola","title":"Ola's Finances","role":"viewer","status":"pending","invitedOn":"2026-12-02T00:00:00Z"}
    ]}
    """;

  private readonly FakeTivApiClient _api = new();

  public FinancesToolsTests()
  {
    _api.JsonByPath["finances/memberships"] = Memberships;
    _api.JsonByPath["finances/assistant"] = """{"ownerId":null,"title":"My Finances","role":"owner"}""";
  }

  [Fact]
  public async Task ListFinances_names_where_the_assistant_works_and_what_is_shared()
  {
    var result = await new FinancesTools(_api).ListFinances();

    Assert.Contains("\"workingIn\":{\"ownerId\":null,\"title\":\"My Finances\"", result);
    Assert.Contains("\"title\":\"Sarah's Finances\",\"ownerDisplayName\":\"Sarah\",\"role\":\"co-editor\",\"status\":\"accepted\"", result);
    Assert.Contains("\"status\":\"pending\"", result);
    Assert.DoesNotContain("ownerPrivileges", result);
    Assert.Equal(new[] { "finances/memberships", "finances/assistant" }, _api.Calls.Select(c => c.Path).ToArray());
  }

  [Theory]
  [InlineData("Sarah's Finances")]
  [InlineData("sarah")]
  [InlineData("owner-sarah")]
  public async Task UseFinances_finds_an_accepted_Finances_by_title_name_or_id_and_stores_the_choice(string wanted)
  {
    var result = await new FinancesTools(_api).UseFinances(wanted);

    var put = Assert.Single(_api.Puts);
    Assert.Equal("finances/assistant", put.Path);
    Assert.Equal("""{"ownerId":"OWNER-SARAH"}""", put.Body);
    Assert.False(string.IsNullOrEmpty(result));
  }

  [Theory]
  [InlineData("mine")]
  [InlineData("My Finances")]
  public async Task UseFinances_mine_goes_home_without_reading_the_memberships(string wanted)
  {
    await new FinancesTools(_api).UseFinances(wanted);

    var put = Assert.Single(_api.Puts);
    Assert.Equal("""{"ownerId":null}""", put.Body);
    Assert.Empty(_api.Calls);
  }

  [Fact]
  public async Task UseFinances_refuses_a_pending_invitation_and_names_what_is_available()
  {
    var refusal = await Assert.ThrowsAsync<McpException>(() => new FinancesTools(_api).UseFinances("Ola's Finances"));

    Assert.Contains("Sarah's Finances", refusal.Message);
    Assert.Empty(_api.Puts);
  }

  [Fact]
  public async Task UseFinances_explains_when_nothing_is_shared()
  {
    _api.JsonByPath["finances/memberships"] = """{"userId":"me","displayName":"tom","memberships":[]}""";

    var refusal = await Assert.ThrowsAsync<McpException>(() => new FinancesTools(_api).UseFinances("Sarah"));

    Assert.Contains("Nobody has shared", refusal.Message);
  }

  [Fact]
  public async Task UseFinances_needs_a_name()
  {
    await Assert.ThrowsAsync<McpException>(() => new FinancesTools(_api).UseFinances("  "));
    Assert.Empty(_api.Calls);
  }
}
