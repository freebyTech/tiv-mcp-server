using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using tivMcp.Api.Models;
using tivMcp.Api.Tests.Fakes;
using tivMcp.Api.Tools;

namespace tivMcp.Api.Tests;

/// <summary>
/// The New Budget Wizard for an assistant: get_budget_wizard_questions lists the website's
/// questions, and create_budget_from_answers sends the user's answers to the API in the shape the
/// website's wizard sends them. What the budget contains is the API's work.
/// </summary>
public class BudgetWizardToolsTests
{
  private readonly FakeTivApiClient _api = new() { JsonToReturn = """{"id":"b-1","estimatedIncome":4200.0,"estimatedSpending":1650.5}""" };

  private BudgetWizardTools Tools => new(_api);

  private JsonElement Sent
  {
    get
    {
      var post = Assert.Single(_api.Posts);
      Assert.Equal("budgeting/budgets/createNewBudget", post.Path);
      return JsonDocument.Parse(post.Body).RootElement;
    }
  }

  private JsonElement Questions => Sent.GetProperty("budgetWizardQuestion");

  // ── The questions ──

  [Fact]
  public void The_questions_are_the_websites_in_its_sections_and_order()
  {
    var list = JsonDocument.Parse(Tools.GetBudgetWizardQuestions()).RootElement;

    Assert.Equal(
      ["Monthly Income", "Food", "Housing", "Transportation", "Medical and Childcare", "Other Monthly Expenses"],
      list.GetProperty("sections").EnumerateArray().Select(section => section.GetProperty("title").GetString())
    );
    var questions = list.GetProperty("sections").EnumerateArray().SelectMany(section => section.GetProperty("questions").EnumerateArray()).ToList();
    Assert.Equal(28, questions.Count);
    Assert.Equal("Do you receive income in the form of monthly paychecks?", questions[0].GetProperty("question").GetString());
    Assert.Equal("paycheckAmount", questions[0].GetProperty("answer").GetString());
    Assert.Equal("paycheckCount", questions[0].GetProperty("countAnswer").GetString());
    Assert.Equal("Do you have other entertainment expenses you pay for on a monthly basis?", questions[^1].GetProperty("question").GetString());
    Assert.Empty(_api.Calls);
    Assert.Empty(_api.Posts);
  }

  [Fact]
  public void Every_question_names_an_answer_the_create_tool_takes_and_every_amount_has_its_question()
  {
    var list = JsonDocument.Parse(Tools.GetBudgetWizardQuestions()).RootElement;
    var questions = list.GetProperty("sections").EnumerateArray().SelectMany(section => section.GetProperty("questions").EnumerateArray()).ToList();
    var answerNames = typeof(BudgetWizardAnswers).GetProperties().Select(property => property.GetCustomAttribute<JsonPropertyNameAttribute>()!.Name).ToList();

    var asked = questions.Select(question => question.GetProperty("answer").GetString()!).ToList();
    var counts = questions.Select(question => question.GetProperty("countAnswer").GetString()).Where(name => name != null).ToList();

    Assert.Equal(asked.Count, asked.Distinct().Count());
    Assert.Equal(answerNames.Order(), asked.Concat(counts!).Order());
    // An assistant filling in an answer reads the same question on the argument itself.
    foreach (var question in questions)
    {
      var property = typeof(BudgetWizardAnswers).GetProperties().Single(candidate => candidate.GetCustomAttribute<JsonPropertyNameAttribute>()!.Name == question.GetProperty("answer").GetString());
      Assert.StartsWith(question.GetProperty("question").GetString()!, property.GetCustomAttribute<DescriptionAttribute>()!.Description);
    }
  }

  [Fact]
  public void The_questions_say_when_a_question_is_only_asked_after_another()
  {
    var list = JsonDocument.Parse(Tools.GetBudgetWizardQuestions()).RootElement;
    var byAnswer = list.GetProperty("sections")
      .EnumerateArray()
      .SelectMany(section => section.GetProperty("questions").EnumerateArray())
      .ToDictionary(question => question.GetProperty("answer").GetString()!, question => question.GetProperty("askOnlyWhen").GetString());

    Assert.Equal("The answer to the mortgage question is no.", byAnswer["rentAmount"]);
    Assert.Equal("The user pays a mortgage or rent.", byAnswer["homeInsuranceAmount"]);
    Assert.Contains("Do you pay utilities?", byAnswer["electricAmount"]);
    Assert.All(new[] { "naturalGasAmount", "waterAmount", "garbageAmount" }, name => Assert.Equal("The user pays utilities.", byAnswer[name]));
    Assert.Null(byAnswer["groceriesAmount"]);
    Assert.Contains("Do not guess", list.GetProperty("howToUse").GetString());
  }

  // ── Creating the budget ──

  [Fact]
  public async Task Sends_the_month_and_the_answers_as_the_websites_wizard_does()
  {
    await Tools.CreateBudgetFromAnswers(
      2026,
      12,
      new BudgetWizardAnswers
      {
        PaycheckAmount = 2100m,
        PaycheckCount = 2,
        GroceriesAmount = 600m,
      }
    );

    Assert.Empty(_api.Calls);
    Assert.Equal("default", Sent.GetProperty("description").GetString());
    Assert.Equal(2026, Sent.GetProperty("year").GetInt32());
    Assert.Equal(12, Sent.GetProperty("month").GetInt32());
    // The API works the totals out from the lines it creates; none are sent.
    Assert.False(Sent.TryGetProperty("estimatedIncome", out _));
    Assert.True(Questions.GetProperty("receivePaychecks").GetBoolean());
    Assert.Equal(2, Questions.GetProperty("paycheckCount").GetInt32());
    Assert.Equal(2100m, Questions.GetProperty("paycheckAmount").GetDecimal());
    Assert.True(Questions.GetProperty("payForGroceries").GetBoolean());
    Assert.Equal(600m, Questions.GetProperty("groceriesAmount").GetDecimal());
  }

  [Fact]
  public async Task A_question_left_out_is_sent_as_no_with_no_amount()
  {
    await Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m });

    foreach (var property in Questions.EnumerateObject())
    {
      if (property.Name is "payForGroceries" or "groceriesAmount")
      {
        continue;
      }
      Assert.True(property.Value.ValueKind is JsonValueKind.False or JsonValueKind.Null, property.Name);
    }
    Assert.Equal(JsonValueKind.Null, Questions.GetProperty("paycheckCount").ValueKind);
  }

  [Fact]
  public async Task Every_answer_reaches_the_api_under_its_own_question()
  {
    var answers = new BudgetWizardAnswers
    {
      PaycheckAmount = 1m,
      RetirementWithdrawalAmount = 2m,
      RetirementWithdrawalCount = 3,
      OtherAccountWithdrawalAmount = 4m,
      GroceriesAmount = 5m,
      RestaurantsAmount = 6m,
      MortgageAmount = 7m,
      HomeInsuranceAmount = 8m,
      PhoneAmount = 9m,
      ElectricAmount = 10m,
      NaturalGasAmount = 11m,
      WaterAmount = 12m,
      GarbageAmount = 13m,
      CableOrSatelliteAmount = 14m,
      InternetAmount = 15m,
      CarFuelAndExpensesAmount = 16m,
      CarLoanAmount = 17m,
      CarInsuranceAmount = 18m,
      OtherTransportationAmount = 19m,
      MedicalInsuranceAmount = 20m,
      OtherMedicalAmount = 21m,
      ChildcareAmount = 22m,
      ChildTuitionAmount = 23m,
      StreamingAmount = 24m,
      OtherEssentialsAmount = 25m,
      TitheAmount = 26m,
      OtherCharityAmount = 27m,
      EntertainmentAmount = 28m,
    };

    await Tools.CreateBudgetFromAnswers(2027, 1, answers);

    var expected = new (string YesNo, string Amount, decimal Value)[]
    {
      ("receivePaychecks", "paycheckAmount", 1m),
      ("usesRetirementFunds", "retirementWithdawlAmount", 2m),
      ("usesOtherAccounts", "accountWithdawlAmount", 4m),
      ("payForGroceries", "groceriesAmount", 5m),
      ("payForRestaurants", "restaurantsAmount", 6m),
      ("payMortgage", "housingAmount", 7m),
      ("payMonthlyInsurance", "insuranceAmount", 8m),
      ("payCellPhone", "cellPhoneAmount", 9m),
      ("payElectric", "electricAmount", 10m),
      ("payGas", "gasAmount", 11m),
      ("payWater", "waterAmount", 12m),
      ("payGarbage", "garbageAmount", 13m),
      ("payCableOrSatellite", "cableOrSatelliteAmount", 14m),
      ("payInternet", "internetAmount", 15m),
      ("gasAndCarExpenses", "gasAndCarExpensesAmount", 16m),
      ("carLoan", "carLoanAmount", 17m),
      ("carInsurance", "carInsuranceAmount", 18m),
      ("busOrOtherExpenses", "busOrOtherExpensesAmount", 19m),
      ("medicalInsurance", "medicalInsuranceAmount", 20m),
      ("otherMedicalExpenses", "otherMedicalExpensesAmount", 21m),
      ("childcareServices", "childcareAmount", 22m),
      ("payChildTuition", "childTuitionAmount", 23m),
      ("payStreaming", "streamingAmount", 24m),
      ("otherEssentials", "otherEssentialsAmount", 25m),
      ("payChurch", "churchAmount", 26m),
      ("otherCharity", "otherCharityAmount", 27m),
      ("entertainmentMoney", "entertainmentAmount", 28m),
    };
    foreach (var (yesNo, amount, value) in expected)
    {
      Assert.True(Questions.GetProperty(yesNo).GetBoolean(), yesNo);
      Assert.Equal(value, Questions.GetProperty(amount).GetDecimal());
    }
    Assert.True(Questions.GetProperty("payUtilities").GetBoolean());
    Assert.False(Questions.GetProperty("payRent").GetBoolean());
    // A count left out is one; a count given is passed on.
    Assert.Equal(1, Questions.GetProperty("paycheckCount").GetInt32());
    Assert.Equal(3, Questions.GetProperty("retirementWithdawlCount").GetInt32());
    Assert.Equal(1, Questions.GetProperty("accountWithdawlCount").GetInt32());
  }

  [Fact]
  public async Task Rent_is_the_housing_payment_when_there_is_no_mortgage()
  {
    await Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { RentAmount = 1450m });

    Assert.False(Questions.GetProperty("payMortgage").GetBoolean());
    Assert.True(Questions.GetProperty("payRent").GetBoolean());
    Assert.Equal(1450m, Questions.GetProperty("housingAmount").GetDecimal());
  }

  [Theory]
  [InlineData(true, false, false, false)]
  [InlineData(false, true, false, false)]
  [InlineData(false, false, true, false)]
  [InlineData(false, false, false, true)]
  public async Task Any_one_utility_bill_answers_the_apis_utilities_question_yes(bool electric, bool gas, bool water, bool garbage)
  {
    await Tools.CreateBudgetFromAnswers(
      2026,
      12,
      new BudgetWizardAnswers
      {
        ElectricAmount = electric ? 90m : null,
        NaturalGasAmount = gas ? 40m : null,
        WaterAmount = water ? 35m : null,
        GarbageAmount = garbage ? 20m : null,
      }
    );

    Assert.True(Questions.GetProperty("payUtilities").GetBoolean());
    Assert.Equal(electric, Questions.GetProperty("payElectric").GetBoolean());
    Assert.Equal(garbage, Questions.GetProperty("payGarbage").GetBoolean());
  }

  [Fact]
  public async Task Without_a_utility_bill_the_utilities_question_is_no()
  {
    await Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { PhoneAmount = 80m, InternetAmount = 60m });

    Assert.False(Questions.GetProperty("payUtilities").GetBoolean());
    Assert.True(Questions.GetProperty("payCellPhone").GetBoolean());
    Assert.True(Questions.GetProperty("payInternet").GetBoolean());
  }

  [Fact]
  public async Task A_named_budget_is_created_under_that_name()
  {
    await Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m }, " Rental house #2 ");

    Assert.Equal("Rental house #2", Sent.GetProperty("description").GetString());
  }

  [Fact]
  public async Task Says_what_was_created_with_the_apis_totals_and_not_the_whole_budget()
  {
    _api.JsonToReturn = """{"id":"b-1","estimatedIncome":4200.0,"estimatedSpending":1650.5,"budgetCategories":[{"description":"A very long budget"}]}""";

    var result = await Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m });

    Assert.Equal(
      "Created the budget for 2026-12 from the wizard answers. Estimated income is 4200.00 and estimated spending is 1650.50 a month. "
        + "Use get_budget_summary to see it; every amount, item and category can be changed with the other budget tools.",
      result
    );
  }

  [Theory]
  [InlineData("")]
  [InlineData("not json")]
  [InlineData("[]")]
  [InlineData("""{"id":"b-1"}""")]
  [InlineData("""{"estimatedIncome":"a lot","estimatedSpending":1}""")]
  public async Task Still_says_the_budget_was_created_when_the_answer_carries_no_totals(string answer)
  {
    _api.JsonToReturn = answer;

    var result = await Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m });

    Assert.StartsWith("Created the budget for 2026-12 from the wizard answers. Use get_budget_summary", result);
  }

  // ── What is refused before anything is sent ──

  [Theory]
  [InlineData(1999, 12)]
  [InlineData(2026, 0)]
  [InlineData(2026, 13)]
  public async Task A_year_or_month_that_is_not_one_is_refused(int year, int month)
  {
    await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(year, month, new BudgetWizardAnswers { GroceriesAmount = 600m }));

    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task No_answers_at_all_is_refused()
  {
    var missing = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, null!));
    var empty = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers()));

    Assert.Contains("get_budget_wizard_questions", missing.Message);
    Assert.StartsWith("No answers were given", empty.Message);
    Assert.Empty(_api.Posts);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-25)]
  public async Task An_amount_of_zero_or_less_is_refused_and_named(int amount)
  {
    var error = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m, StreamingAmount = amount }));

    Assert.Equal("streamingAmount must be above zero. Leave it out when the user's answer is no.", error.Message);
    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task A_mortgage_and_rent_together_are_refused()
  {
    var error = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { MortgageAmount = 1800m, RentAmount = 900m }));

    Assert.StartsWith("Give mortgageAmount or rentAmount, not both", error.Message);
    Assert.Empty(_api.Posts);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(32)]
  public async Task A_number_of_paychecks_outside_one_to_thirty_one_is_refused(int count)
  {
    var error = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { PaycheckAmount = 2100m, PaycheckCount = count }));

    Assert.Equal("paycheckCount must be between 1 and 31.", error.Message);
    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task A_count_without_its_amount_is_refused()
  {
    var error = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m, RetirementWithdrawalCount = 2 }));

    Assert.Equal("retirementWithdrawalCount was given without retirementWithdrawalAmount. Give the amount too, or leave both out.", error.Message);
    Assert.Empty(_api.Posts);
  }

  [Fact]
  public async Task The_apis_refusal_is_passed_on()
  {
    _api.PostFailure = new McpException("trackItsValue refused this request: A budget named 'default' already exists for 2026-12.");

    var error = await Assert.ThrowsAsync<McpException>(() => Tools.CreateBudgetFromAnswers(2026, 12, new BudgetWizardAnswers { GroceriesAmount = 600m }));

    Assert.Contains("already exists for 2026-12", error.Message);
  }
}
