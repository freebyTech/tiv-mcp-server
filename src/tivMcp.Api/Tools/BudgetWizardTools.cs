using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using tivMcp.Api.Models;
using tivMcp.Api.Services.Interfaces;

namespace tivMcp.Api.Tools;

/// <summary>
/// The website's New Budget Wizard, for an assistant: the questions to ask the user, and the tool
/// that sends their answers to the trackItsValue API. The API builds the budget from the answers,
/// exactly as it does for the website; nothing about the budget is worked out here.
/// </summary>
[McpServerToolType]
public sealed class BudgetWizardTools
{
  private const string CreatePath = "budgeting/budgets/createNewBudget";

  /// <summary>The most paychecks or withdrawals a month the API takes: one a day.</summary>
  private const int MaxTimesPerMonth = 31;

  private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

  private readonly ITivApiClient _tivApi;

  /// <summary>
  /// Constructor.
  /// </summary>
  public BudgetWizardTools(ITivApiClient tivApi)
  {
    _tivApi = tivApi;
  }

  /// <summary>
  /// The wizard's questions, in the website's order. No request is made.
  /// </summary>
  [McpServerTool(Name = "get_budget_wizard_questions", Title = "Get Budget Wizard Questions", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
  [Description(
    "Get the questions of the New Budget Wizard, which builds a budget from the user's answers about their income and bills. "
      + "Call this before create_budget_from_answers, ask the user the questions, and pass their answers to that tool. "
      + "The list is the same for every user and reads none of their data."
  )]
  public string GetBudgetWizardQuestions()
  {
    return JsonSerializer.Serialize(
      new
      {
        howToUse = "Ask the user these questions, a section at a time rather than one by one. Rough numbers are fine: every amount can be changed once the budget exists. "
          + "For each yes, get the amount and put it in the named answer of create_budget_from_answers. Leave an answer out for no. "
          + "Do not guess or fill in an amount the user did not give. When they have answered, call create_budget_from_answers once with all the answers.",
        sections = Sections.Select(section => new
        {
          title = section.Title,
          questions = section.Questions.Select(question => new
          {
            question = question.Text,
            answer = question.Answer,
            ifYesAsk = question.IfYesAsk,
            countAnswer = question.CountAnswer,
            askOnlyWhen = question.AskOnlyWhen,
          }),
        }),
      },
      Indented
    );
  }

  /// <summary>
  /// POST budgeting/budgets/createNewBudget
  /// </summary>
  [McpServerTool(Name = "create_budget_from_answers", Title = "Create Budget from Wizard Answers", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
  [Description(
    "Create the budget for a month that does not have one yet from the user's answers to the New Budget Wizard's questions, as the website's wizard does. "
      + "Use this for a user's first budget, or when they want to start a month fresh instead of copying an earlier one (create_budget copies). "
      + "First call get_budget_wizard_questions and ask the user the questions; pass only what they told you. "
      + "Each answer given becomes a budget item with that amount under its category, and each paycheck or withdrawal becomes its own income item. "
      + "It is refused when the month already has a budget. Afterwards every amount, item and category can be changed with the other budget tools."
  )]
  public async Task<string> CreateBudgetFromAnswers(
    [Description("The four-digit year of the budget to create, for example 2026.")] int year,
    [Description("The month of the budget to create, 1 (January) to 12 (December).")] int month,
    [Description("The user's answers. Give an amount for each question they answered yes to, and leave the rest out.")] BudgetWizardAnswers answers,
    [Description("The budget's name. Leave empty for the user's main budget, which is named 'default'.")] string? budgetName = null,
    CancellationToken cancellationToken = default
  )
  {
    ToolArguments.RequireYear(year);
    ToolArguments.RequireMonth(month);
    var description = ToolArguments.BudgetDescriptionOrDefault(budgetName);

    if (answers == null)
    {
      throw new McpException("answers is required. Call get_budget_wizard_questions, ask the user the questions, and pass their answers.");
    }

    var amounts = Amounts(answers);
    foreach (var (name, amount) in amounts)
    {
      if (amount is <= 0)
      {
        throw new McpException($"{name} must be above zero. Leave it out when the user's answer is no.");
      }
    }

    if (amounts.All(entry => entry.Amount == null))
    {
      throw new McpException("No answers were given, so there is nothing to build a budget from. Give an amount for each question the user answered yes to.");
    }

    if (answers.MortgageAmount.HasValue && answers.RentAmount.HasValue)
    {
      throw new McpException("Give mortgageAmount or rentAmount, not both: the wizard takes one housing payment. A second one can be added afterwards with add_item.");
    }

    RequireCount(nameof(answers.PaycheckCount), answers.PaycheckCount, nameof(answers.PaycheckAmount), answers.PaycheckAmount);
    RequireCount(nameof(answers.RetirementWithdrawalCount), answers.RetirementWithdrawalCount, nameof(answers.RetirementWithdrawalAmount), answers.RetirementWithdrawalAmount);
    RequireCount(nameof(answers.OtherAccountWithdrawalCount), answers.OtherAccountWithdrawalCount, nameof(answers.OtherAccountWithdrawalAmount), answers.OtherAccountWithdrawalAmount);

    var request = new BudgetWizardRequest
    {
      Description = description,
      Year = year,
      Month = month,
      BudgetWizardQuestion = ToQuestions(answers),
    };

    // The API answers with the whole new budget, which is not passed on: get_budget_summary shows it far more cheaply.
    var created = await _tivApi.PostJsonAsync(CreatePath, JsonSerializer.Serialize(request), cancellationToken);

    return $"Created the budget for {year}-{month:00} from the wizard answers.{Estimates(created)} "
      + "Use get_budget_summary to see it; every amount, item and category can be changed with the other budget tools.";
  }

  /// <summary>
  /// The answers as the API's wizard request: an amount is a yes, a missing one a no. The four
  /// utility bills sit under the API's "do you pay utilities" question, which is yes when any of them is.
  /// </summary>
  public static BudgetWizardQuestions ToQuestions(BudgetWizardAnswers answers)
  {
    var paysMortgage = answers.MortgageAmount.HasValue;
    var paysRent = !paysMortgage && answers.RentAmount.HasValue;

    return new BudgetWizardQuestions
    {
      ReceivePaychecks = answers.PaycheckAmount.HasValue,
      PaycheckCount = answers.PaycheckAmount.HasValue ? answers.PaycheckCount ?? 1 : null,
      PaycheckAmount = answers.PaycheckAmount,
      UsesRetirementFunds = answers.RetirementWithdrawalAmount.HasValue,
      RetirementWithdawlCount = answers.RetirementWithdrawalAmount.HasValue ? answers.RetirementWithdrawalCount ?? 1 : null,
      RetirementWithdawlAmount = answers.RetirementWithdrawalAmount,
      UsesOtherAccounts = answers.OtherAccountWithdrawalAmount.HasValue,
      AccountWithdawlCount = answers.OtherAccountWithdrawalAmount.HasValue ? answers.OtherAccountWithdrawalCount ?? 1 : null,
      AccountWithdawlAmount = answers.OtherAccountWithdrawalAmount,

      PayForGroceries = answers.GroceriesAmount.HasValue,
      GroceriesAmount = answers.GroceriesAmount,
      PayForRestaurants = answers.RestaurantsAmount.HasValue,
      RestaurantsAmount = answers.RestaurantsAmount,

      PayMortgage = paysMortgage,
      PayRent = paysRent,
      HousingAmount = paysMortgage ? answers.MortgageAmount : answers.RentAmount,
      PayMonthlyInsurance = answers.HomeInsuranceAmount.HasValue,
      InsuranceAmount = answers.HomeInsuranceAmount,

      PayCellPhone = answers.PhoneAmount.HasValue,
      CellPhoneAmount = answers.PhoneAmount,
      PayUtilities = answers.ElectricAmount.HasValue || answers.NaturalGasAmount.HasValue || answers.WaterAmount.HasValue || answers.GarbageAmount.HasValue,
      PayElectric = answers.ElectricAmount.HasValue,
      ElectricAmount = answers.ElectricAmount,
      PayGas = answers.NaturalGasAmount.HasValue,
      GasAmount = answers.NaturalGasAmount,
      PayWater = answers.WaterAmount.HasValue,
      WaterAmount = answers.WaterAmount,
      PayGarbage = answers.GarbageAmount.HasValue,
      GarbageAmount = answers.GarbageAmount,
      PayCableOrSatellite = answers.CableOrSatelliteAmount.HasValue,
      CableOrSatelliteAmount = answers.CableOrSatelliteAmount,
      PayInternet = answers.InternetAmount.HasValue,
      InternetAmount = answers.InternetAmount,

      GasAndCarExpenses = answers.CarFuelAndExpensesAmount.HasValue,
      GasAndCarExpensesAmount = answers.CarFuelAndExpensesAmount,
      CarLoan = answers.CarLoanAmount.HasValue,
      CarLoanAmount = answers.CarLoanAmount,
      CarInsurance = answers.CarInsuranceAmount.HasValue,
      CarInsuranceAmount = answers.CarInsuranceAmount,
      BusOrOtherExpenses = answers.OtherTransportationAmount.HasValue,
      BusOrOtherExpensesAmount = answers.OtherTransportationAmount,

      MedicalInsurance = answers.MedicalInsuranceAmount.HasValue,
      MedicalInsuranceAmount = answers.MedicalInsuranceAmount,
      OtherMedicalExpenses = answers.OtherMedicalAmount.HasValue,
      OtherMedicalExpensesAmount = answers.OtherMedicalAmount,
      ChildcareServices = answers.ChildcareAmount.HasValue,
      ChildcareAmount = answers.ChildcareAmount,
      PayChildTuition = answers.ChildTuitionAmount.HasValue,
      ChildTuitionAmount = answers.ChildTuitionAmount,

      PayStreaming = answers.StreamingAmount.HasValue,
      StreamingAmount = answers.StreamingAmount,
      OtherEssentials = answers.OtherEssentialsAmount.HasValue,
      OtherEssentialsAmount = answers.OtherEssentialsAmount,
      PayChurch = answers.TitheAmount.HasValue,
      ChurchAmount = answers.TitheAmount,
      OtherCharity = answers.OtherCharityAmount.HasValue,
      OtherCharityAmount = answers.OtherCharityAmount,
      EntertainmentMoney = answers.EntertainmentAmount.HasValue,
      EntertainmentAmount = answers.EntertainmentAmount,
    };
  }

  /// <summary>Every amount of the answers under the name the assistant gave it by.</summary>
  private static (string Name, decimal? Amount)[] Amounts(BudgetWizardAnswers answers) =>
    [
      ("paycheckAmount", answers.PaycheckAmount),
      ("retirementWithdrawalAmount", answers.RetirementWithdrawalAmount),
      ("otherAccountWithdrawalAmount", answers.OtherAccountWithdrawalAmount),
      ("groceriesAmount", answers.GroceriesAmount),
      ("restaurantsAmount", answers.RestaurantsAmount),
      ("mortgageAmount", answers.MortgageAmount),
      ("rentAmount", answers.RentAmount),
      ("homeInsuranceAmount", answers.HomeInsuranceAmount),
      ("phoneAmount", answers.PhoneAmount),
      ("electricAmount", answers.ElectricAmount),
      ("naturalGasAmount", answers.NaturalGasAmount),
      ("waterAmount", answers.WaterAmount),
      ("garbageAmount", answers.GarbageAmount),
      ("cableOrSatelliteAmount", answers.CableOrSatelliteAmount),
      ("internetAmount", answers.InternetAmount),
      ("carFuelAndExpensesAmount", answers.CarFuelAndExpensesAmount),
      ("carLoanAmount", answers.CarLoanAmount),
      ("carInsuranceAmount", answers.CarInsuranceAmount),
      ("otherTransportationAmount", answers.OtherTransportationAmount),
      ("medicalInsuranceAmount", answers.MedicalInsuranceAmount),
      ("otherMedicalAmount", answers.OtherMedicalAmount),
      ("childcareAmount", answers.ChildcareAmount),
      ("childTuitionAmount", answers.ChildTuitionAmount),
      ("streamingAmount", answers.StreamingAmount),
      ("otherEssentialsAmount", answers.OtherEssentialsAmount),
      ("titheAmount", answers.TitheAmount),
      ("otherCharityAmount", answers.OtherCharityAmount),
      ("entertainmentAmount", answers.EntertainmentAmount),
    ];

  private static void RequireCount(string countName, int? count, string amountName, decimal? amount)
  {
    countName = Camel(countName);
    amountName = Camel(amountName);
    if (!count.HasValue)
    {
      return;
    }

    if (!amount.HasValue)
    {
      throw new McpException($"{countName} was given without {amountName}. Give the amount too, or leave both out.");
    }

    if (count.Value < 1 || count.Value > MaxTimesPerMonth)
    {
      throw new McpException($"{countName} must be between 1 and {MaxTimesPerMonth}.");
    }
  }

  private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];

  /// <summary>
  /// The estimated income and spending the API worked out for the new budget, as a sentence;
  /// empty when the API's answer does not carry them.
  /// </summary>
  private static string Estimates(string createdJson)
  {
    if (string.IsNullOrWhiteSpace(createdJson))
    {
      return "";
    }

    try
    {
      using var document = JsonDocument.Parse(createdJson);
      var root = document.RootElement;
      if (
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("estimatedIncome", out var income)
        && root.TryGetProperty("estimatedSpending", out var spending)
        && income.ValueKind == JsonValueKind.Number
        && spending.ValueKind == JsonValueKind.Number
      )
      {
        return $" Estimated income is {income.GetDecimal().ToString("0.00", CultureInfo.InvariantCulture)} and estimated spending is {spending.GetDecimal().ToString("0.00", CultureInfo.InvariantCulture)} a month.";
      }
    }
    catch (JsonException)
    {
      // The budget was created; only the two totals are left out of the answer.
    }

    return "";
  }

  // ── The questions, in the website wizard's order ──

  private sealed record Question(string Text, string Answer, string IfYesAsk, string? CountAnswer = null, string? AskOnlyWhen = null);

  private sealed record Section(string Title, Question[] Questions);

  private const string AmountAMonth = "The approximate amount a month.";

  private static readonly Section[] Sections =
  [
    new(
      "Monthly Income",
      [
        new(BudgetWizardText.Paychecks, "paycheckAmount", "The number of paychecks a month, and the approximate amount of one paycheck.", "paycheckCount"),
        new(BudgetWizardText.Retirement, "retirementWithdrawalAmount", "The number of times a month, and the approximate amount of one withdrawal.", "retirementWithdrawalCount"),
        new(BudgetWizardText.OtherAccounts, "otherAccountWithdrawalAmount", "The number of times a month, and the approximate amount of one withdrawal.", "otherAccountWithdrawalCount"),
      ]
    ),
    new("Food", [new(BudgetWizardText.Groceries, "groceriesAmount", AmountAMonth), new(BudgetWizardText.Restaurants, "restaurantsAmount", AmountAMonth)]),
    new(
      "Housing",
      [
        new(BudgetWizardText.Mortgage, "mortgageAmount", "The payment amount."),
        new(BudgetWizardText.Rent, "rentAmount", "The payment amount.", AskOnlyWhen: "The answer to the mortgage question is no."),
        new(BudgetWizardText.HomeInsurance, "homeInsuranceAmount", "The insurance payment amount.", AskOnlyWhen: "The user pays a mortgage or rent."),
        new(BudgetWizardText.Phone, "phoneAmount", AmountAMonth),
        new(BudgetWizardText.Electric, "electricAmount", AmountAMonth, AskOnlyWhen: "The user pays utilities. Ask \"Do you pay utilities?\" first."),
        new(BudgetWizardText.NaturalGas, "naturalGasAmount", AmountAMonth, AskOnlyWhen: "The user pays utilities."),
        new(BudgetWizardText.Water, "waterAmount", AmountAMonth, AskOnlyWhen: "The user pays utilities."),
        new(BudgetWizardText.Garbage, "garbageAmount", AmountAMonth, AskOnlyWhen: "The user pays utilities."),
        new(BudgetWizardText.CableOrSatellite, "cableOrSatelliteAmount", AmountAMonth),
        new(BudgetWizardText.Internet, "internetAmount", AmountAMonth),
      ]
    ),
    new(
      "Transportation",
      [
        new(BudgetWizardText.CarFuelAndExpenses, "carFuelAndExpensesAmount", AmountAMonth),
        new(BudgetWizardText.CarLoan, "carLoanAmount", "The car loan payment."),
        new(BudgetWizardText.CarInsurance, "carInsuranceAmount", "The insurance payment a month."),
        new(BudgetWizardText.OtherTransportation, "otherTransportationAmount", AmountAMonth),
      ]
    ),
    new(
      "Medical and Childcare",
      [
        new(BudgetWizardText.MedicalInsurance, "medicalInsuranceAmount", AmountAMonth),
        new(BudgetWizardText.OtherMedical, "otherMedicalAmount", "The average amount a month."),
        new(BudgetWizardText.Childcare, "childcareAmount", AmountAMonth),
        new(BudgetWizardText.ChildTuition, "childTuitionAmount", AmountAMonth),
      ]
    ),
    new(
      "Other Monthly Expenses",
      [
        new(BudgetWizardText.Streaming, "streamingAmount", AmountAMonth),
        new(BudgetWizardText.OtherEssentials, "otherEssentialsAmount", AmountAMonth),
        new(BudgetWizardText.Tithe, "titheAmount", "The average amount a month."),
        new(BudgetWizardText.OtherCharity, "otherCharityAmount", "The average amount a month."),
        new(BudgetWizardText.Entertainment, "entertainmentAmount", "The average amount a month."),
      ]
    ),
  ];
}
