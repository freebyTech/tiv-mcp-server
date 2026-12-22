using System.ComponentModel;
using System.Text.Json.Serialization;

namespace tivMcp.Api.Models;

/// <summary>
/// The user's answers to the New Budget Wizard's questions, as the create_budget_from_answers tool
/// takes them. Each amount stands for one yes/no question of the website's wizard: an amount is a
/// Yes, and a question left out is a No. The questions are worded as the website words them.
/// </summary>
public class BudgetWizardAnswers
{
  // ── Monthly income ──

  /// <summary>Amount of one paycheck.</summary>
  [JsonPropertyName("paycheckAmount")]
  [Description(BudgetWizardText.Paychecks + " If yes: the approximate amount of one paycheck. Leave out for no.")]
  public decimal? PaycheckAmount { get; set; }

  /// <summary>Paychecks a month.</summary>
  [JsonPropertyName("paycheckCount")]
  [Description("The number of paychecks a month. Each becomes its own line (Paycheck 1, Paycheck 2). 1 when left out.")]
  public int? PaycheckCount { get; set; }

  /// <summary>Amount of one retirement fund withdrawal.</summary>
  [JsonPropertyName("retirementWithdrawalAmount")]
  [Description(BudgetWizardText.Retirement + " If yes: the approximate amount of one withdrawal. Leave out for no.")]
  public decimal? RetirementWithdrawalAmount { get; set; }

  /// <summary>Retirement fund withdrawals a month.</summary>
  [JsonPropertyName("retirementWithdrawalCount")]
  [Description("The number of retirement fund withdrawals a month. 1 when left out.")]
  public int? RetirementWithdrawalCount { get; set; }

  /// <summary>Amount of one withdrawal from another account.</summary>
  [JsonPropertyName("otherAccountWithdrawalAmount")]
  [Description(BudgetWizardText.OtherAccounts + " If yes: the approximate amount of one withdrawal. Leave out for no.")]
  public decimal? OtherAccountWithdrawalAmount { get; set; }

  /// <summary>Withdrawals from other accounts a month.</summary>
  [JsonPropertyName("otherAccountWithdrawalCount")]
  [Description("The number of withdrawals from other accounts a month. 1 when left out.")]
  public int? OtherAccountWithdrawalCount { get; set; }

  // ── Food ──

  /// <summary>Groceries a month.</summary>
  [JsonPropertyName("groceriesAmount")]
  [Description(BudgetWizardText.Groceries + BudgetWizardText.MonthlyAmount)]
  public decimal? GroceriesAmount { get; set; }

  /// <summary>Restaurants a month.</summary>
  [JsonPropertyName("restaurantsAmount")]
  [Description(BudgetWizardText.Restaurants + BudgetWizardText.MonthlyAmount)]
  public decimal? RestaurantsAmount { get; set; }

  // ── Housing ──

  /// <summary>Mortgage payment.</summary>
  [JsonPropertyName("mortgageAmount")]
  [Description(BudgetWizardText.Mortgage + " If yes: the payment amount. Leave out for no. Do not give both this and rentAmount.")]
  public decimal? MortgageAmount { get; set; }

  /// <summary>Rent payment.</summary>
  [JsonPropertyName("rentAmount")]
  [Description(BudgetWizardText.Rent + " Only asked when there is no mortgage. If yes: the payment amount. Leave out for no.")]
  public decimal? RentAmount { get; set; }

  /// <summary>Home or renter's insurance a month.</summary>
  [JsonPropertyName("homeInsuranceAmount")]
  [Description(BudgetWizardText.HomeInsurance + " Asked when there is a mortgage or rent." + BudgetWizardText.MonthlyAmount)]
  public decimal? HomeInsuranceAmount { get; set; }

  // ── Phone, utilities, cable and internet ──

  /// <summary>Cellphone or home phone a month.</summary>
  [JsonPropertyName("phoneAmount")]
  [Description(BudgetWizardText.Phone + BudgetWizardText.MonthlyAmount)]
  public decimal? PhoneAmount { get; set; }

  /// <summary>Electric bill a month.</summary>
  [JsonPropertyName("electricAmount")]
  [Description(BudgetWizardText.Electric + BudgetWizardText.MonthlyAmount)]
  public decimal? ElectricAmount { get; set; }

  /// <summary>Natural gas bill a month.</summary>
  [JsonPropertyName("naturalGasAmount")]
  [Description(BudgetWizardText.NaturalGas + " This is the utility, not fuel for a car." + BudgetWizardText.MonthlyAmount)]
  public decimal? NaturalGasAmount { get; set; }

  /// <summary>Water bill a month.</summary>
  [JsonPropertyName("waterAmount")]
  [Description(BudgetWizardText.Water + BudgetWizardText.MonthlyAmount)]
  public decimal? WaterAmount { get; set; }

  /// <summary>Garbage bill a month.</summary>
  [JsonPropertyName("garbageAmount")]
  [Description(BudgetWizardText.Garbage + BudgetWizardText.MonthlyAmount)]
  public decimal? GarbageAmount { get; set; }

  /// <summary>Cable or satellite a month.</summary>
  [JsonPropertyName("cableOrSatelliteAmount")]
  [Description(BudgetWizardText.CableOrSatellite + BudgetWizardText.MonthlyAmount)]
  public decimal? CableOrSatelliteAmount { get; set; }

  /// <summary>Separate internet service a month.</summary>
  [JsonPropertyName("internetAmount")]
  [Description(BudgetWizardText.Internet + BudgetWizardText.MonthlyAmount)]
  public decimal? InternetAmount { get; set; }

  // ── Transportation ──

  /// <summary>Fuel and other car expenses a month.</summary>
  [JsonPropertyName("carFuelAndExpensesAmount")]
  [Description(BudgetWizardText.CarFuelAndExpenses + BudgetWizardText.MonthlyAmount)]
  public decimal? CarFuelAndExpensesAmount { get; set; }

  /// <summary>Car loan payment.</summary>
  [JsonPropertyName("carLoanAmount")]
  [Description(BudgetWizardText.CarLoan + BudgetWizardText.MonthlyAmount)]
  public decimal? CarLoanAmount { get; set; }

  /// <summary>Car insurance a month.</summary>
  [JsonPropertyName("carInsuranceAmount")]
  [Description(BudgetWizardText.CarInsurance + BudgetWizardText.MonthlyAmount)]
  public decimal? CarInsuranceAmount { get; set; }

  /// <summary>Bus fares or other transportation a month.</summary>
  [JsonPropertyName("otherTransportationAmount")]
  [Description(BudgetWizardText.OtherTransportation + BudgetWizardText.MonthlyAmount)]
  public decimal? OtherTransportationAmount { get; set; }

  // ── Medical and childcare ──

  /// <summary>Medical insurance a month.</summary>
  [JsonPropertyName("medicalInsuranceAmount")]
  [Description(BudgetWizardText.MedicalInsurance + BudgetWizardText.MonthlyAmount)]
  public decimal? MedicalInsuranceAmount { get; set; }

  /// <summary>Other medical expenses a month.</summary>
  [JsonPropertyName("otherMedicalAmount")]
  [Description(BudgetWizardText.OtherMedical + BudgetWizardText.MonthlyAmount)]
  public decimal? OtherMedicalAmount { get; set; }

  /// <summary>Childcare a month.</summary>
  [JsonPropertyName("childcareAmount")]
  [Description(BudgetWizardText.Childcare + BudgetWizardText.MonthlyAmount)]
  public decimal? ChildcareAmount { get; set; }

  /// <summary>Children's school tuition a month.</summary>
  [JsonPropertyName("childTuitionAmount")]
  [Description(BudgetWizardText.ChildTuition + BudgetWizardText.MonthlyAmount)]
  public decimal? ChildTuitionAmount { get; set; }

  // ── Other monthly expenses ──

  /// <summary>Streaming services a month.</summary>
  [JsonPropertyName("streamingAmount")]
  [Description(BudgetWizardText.Streaming + BudgetWizardText.MonthlyAmount)]
  public decimal? StreamingAmount { get; set; }

  /// <summary>Other essentials a month.</summary>
  [JsonPropertyName("otherEssentialsAmount")]
  [Description(BudgetWizardText.OtherEssentials + BudgetWizardText.MonthlyAmount)]
  public decimal? OtherEssentialsAmount { get; set; }

  /// <summary>Church tithe a month.</summary>
  [JsonPropertyName("titheAmount")]
  [Description(BudgetWizardText.Tithe + BudgetWizardText.MonthlyAmount)]
  public decimal? TitheAmount { get; set; }

  /// <summary>Other charitable giving a month.</summary>
  [JsonPropertyName("otherCharityAmount")]
  [Description(BudgetWizardText.OtherCharity + BudgetWizardText.MonthlyAmount)]
  public decimal? OtherCharityAmount { get; set; }

  /// <summary>Entertainment a month.</summary>
  [JsonPropertyName("entertainmentAmount")]
  [Description(BudgetWizardText.Entertainment + BudgetWizardText.MonthlyAmount)]
  public decimal? EntertainmentAmount { get; set; }
}

/// <summary>
/// The wizard's questions, worded as the website's New Budget Wizard words them. Used for the
/// answers' descriptions and for the list get_budget_wizard_questions returns, so the two agree.
/// </summary>
public static class BudgetWizardText
{
  /// <summary>How an expense question's amount is given.</summary>
  public const string MonthlyAmount = " If yes: the approximate amount a month. Leave out for no.";

#pragma warning disable CS1591 // One constant per question; the text is its own description.
  public const string Paychecks = "Do you receive income in the form of monthly paychecks?";
  public const string Retirement = "Do you use money withdrawn from a retirement fund on a monthly basis?";
  public const string OtherAccounts = "Do you withdraw money from other account(s) on a monthly basis?";
  public const string Groceries = "Do you pay for groceries?";
  public const string Restaurants = "Do you go out to eat?";
  public const string Mortgage = "Do you pay a home mortgage?";
  public const string Rent = "Do you pay rent?";
  public const string HomeInsurance = "Are you paying for or amortizing home or renter's insurance on a monthly basis?";
  public const string Phone = "Do you pay for a cellphone or home phone?";
  public const string Electric = "Do you pay an electric bill?";
  public const string NaturalGas = "Do you pay a gas bill?";
  public const string Water = "Do you pay a water bill?";
  public const string Garbage = "Do you pay a garbage bill?";
  public const string CableOrSatellite = "Do you pay for cable or satellite service(s)?";
  public const string Internet = "Do you pay for a separate internet service?";
  public const string CarFuelAndExpenses = "Do you pay for gas or other car expenses?";
  public const string CarLoan = "Are you paying a monthly car loan?";
  public const string CarInsurance = "Are you paying for or amortizing car insurance?";
  public const string OtherTransportation = "Are you paying for bus fares or other monthly transportation expenses?";
  public const string MedicalInsurance = "Are you paying for medical insurance on a monthly basis?";
  public const string OtherMedical = "Are you paying other medical expenses on a monthly basis?";
  public const string Childcare = "Are you paying for monthly childcare expenses?";
  public const string ChildTuition = "Are you paying for or amortizing children's school tuition or other expenses?";
  public const string Streaming = "Do you pay for streaming service(s)?";
  public const string OtherEssentials = "Do you have other miscellaneous essentials you pay for on a monthly basis?";
  public const string Tithe = "Do you tithe to your church?";
  public const string OtherCharity = "Do you give to other charity(s) on a monthly basis?";
  public const string Entertainment = "Do you have other entertainment expenses you pay for on a monthly basis?";
#pragma warning restore CS1591
}
