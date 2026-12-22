using System.Text.Json.Serialization;

namespace tivMcp.Api.Models;

/// <summary>
/// The body of the trackItsValue API's wizard request (POST budgeting/budgets/createNewBudget),
/// the one the website's New Budget Wizard sends. The API builds the categories and items and
/// works out the estimated income and spending from them; totals sent here are not used.
/// </summary>
public class BudgetWizardRequest
{
  /// <summary>The name of the budget to create.</summary>
  [JsonPropertyName("description")]
  public string Description { get; set; }

  /// <summary>The year of the budget to create.</summary>
  [JsonPropertyName("year")]
  public int Year { get; set; }

  /// <summary>The month of the budget to create, 1 to 12.</summary>
  [JsonPropertyName("month")]
  public int Month { get; set; }

  /// <summary>The wizard's questions, each a yes/no with its amount.</summary>
  [JsonPropertyName("budgetWizardQuestion")]
  public BudgetWizardQuestions BudgetWizardQuestion { get; set; }
}

/// <summary>
/// The wizard's questions as the API names them (spelling included). A question answered no
/// carries a null amount, as the website sends it.
/// </summary>
public class BudgetWizardQuestions
{
#pragma warning disable CS1591 // The API's own field names, one yes/no and one amount per question.
  [JsonPropertyName("receivePaychecks")]
  public bool ReceivePaychecks { get; set; }

  [JsonPropertyName("paycheckCount")]
  public int? PaycheckCount { get; set; }

  [JsonPropertyName("paycheckAmount")]
  public decimal? PaycheckAmount { get; set; }

  [JsonPropertyName("usesRetirementFunds")]
  public bool UsesRetirementFunds { get; set; }

  [JsonPropertyName("retirementWithdawlCount")]
  public int? RetirementWithdawlCount { get; set; }

  [JsonPropertyName("retirementWithdawlAmount")]
  public decimal? RetirementWithdawlAmount { get; set; }

  [JsonPropertyName("usesOtherAccounts")]
  public bool UsesOtherAccounts { get; set; }

  [JsonPropertyName("accountWithdawlCount")]
  public int? AccountWithdawlCount { get; set; }

  [JsonPropertyName("accountWithdawlAmount")]
  public decimal? AccountWithdawlAmount { get; set; }

  [JsonPropertyName("payForGroceries")]
  public bool PayForGroceries { get; set; }

  [JsonPropertyName("groceriesAmount")]
  public decimal? GroceriesAmount { get; set; }

  [JsonPropertyName("payForRestaurants")]
  public bool PayForRestaurants { get; set; }

  [JsonPropertyName("restaurantsAmount")]
  public decimal? RestaurantsAmount { get; set; }

  [JsonPropertyName("payMortgage")]
  public bool PayMortgage { get; set; }

  [JsonPropertyName("payRent")]
  public bool PayRent { get; set; }

  [JsonPropertyName("housingAmount")]
  public decimal? HousingAmount { get; set; }

  [JsonPropertyName("payMonthlyInsurance")]
  public bool PayMonthlyInsurance { get; set; }

  [JsonPropertyName("insuranceAmount")]
  public decimal? InsuranceAmount { get; set; }

  [JsonPropertyName("payCellPhone")]
  public bool PayCellPhone { get; set; }

  [JsonPropertyName("cellPhoneAmount")]
  public decimal? CellPhoneAmount { get; set; }

  [JsonPropertyName("payUtilities")]
  public bool PayUtilities { get; set; }

  [JsonPropertyName("payElectric")]
  public bool PayElectric { get; set; }

  [JsonPropertyName("electricAmount")]
  public decimal? ElectricAmount { get; set; }

  [JsonPropertyName("payGas")]
  public bool PayGas { get; set; }

  [JsonPropertyName("gasAmount")]
  public decimal? GasAmount { get; set; }

  [JsonPropertyName("payWater")]
  public bool PayWater { get; set; }

  [JsonPropertyName("waterAmount")]
  public decimal? WaterAmount { get; set; }

  [JsonPropertyName("payGarbage")]
  public bool PayGarbage { get; set; }

  [JsonPropertyName("garbageAmount")]
  public decimal? GarbageAmount { get; set; }

  [JsonPropertyName("payCableOrSatellite")]
  public bool PayCableOrSatellite { get; set; }

  [JsonPropertyName("cableOrSatelliteAmount")]
  public decimal? CableOrSatelliteAmount { get; set; }

  [JsonPropertyName("payInternet")]
  public bool PayInternet { get; set; }

  [JsonPropertyName("internetAmount")]
  public decimal? InternetAmount { get; set; }

  [JsonPropertyName("gasAndCarExpenses")]
  public bool GasAndCarExpenses { get; set; }

  [JsonPropertyName("gasAndCarExpensesAmount")]
  public decimal? GasAndCarExpensesAmount { get; set; }

  [JsonPropertyName("carLoan")]
  public bool CarLoan { get; set; }

  [JsonPropertyName("carLoanAmount")]
  public decimal? CarLoanAmount { get; set; }

  [JsonPropertyName("carInsurance")]
  public bool CarInsurance { get; set; }

  [JsonPropertyName("carInsuranceAmount")]
  public decimal? CarInsuranceAmount { get; set; }

  [JsonPropertyName("busOrOtherExpenses")]
  public bool BusOrOtherExpenses { get; set; }

  [JsonPropertyName("busOrOtherExpensesAmount")]
  public decimal? BusOrOtherExpensesAmount { get; set; }

  [JsonPropertyName("medicalInsurance")]
  public bool MedicalInsurance { get; set; }

  [JsonPropertyName("medicalInsuranceAmount")]
  public decimal? MedicalInsuranceAmount { get; set; }

  [JsonPropertyName("otherMedicalExpenses")]
  public bool OtherMedicalExpenses { get; set; }

  [JsonPropertyName("otherMedicalExpensesAmount")]
  public decimal? OtherMedicalExpensesAmount { get; set; }

  [JsonPropertyName("childcareServices")]
  public bool ChildcareServices { get; set; }

  [JsonPropertyName("childcareAmount")]
  public decimal? ChildcareAmount { get; set; }

  [JsonPropertyName("payChildTuition")]
  public bool PayChildTuition { get; set; }

  [JsonPropertyName("childTuitionAmount")]
  public decimal? ChildTuitionAmount { get; set; }

  [JsonPropertyName("payStreaming")]
  public bool PayStreaming { get; set; }

  [JsonPropertyName("streamingAmount")]
  public decimal? StreamingAmount { get; set; }

  [JsonPropertyName("otherEssentials")]
  public bool OtherEssentials { get; set; }

  [JsonPropertyName("otherEssentialsAmount")]
  public decimal? OtherEssentialsAmount { get; set; }

  [JsonPropertyName("payChurch")]
  public bool PayChurch { get; set; }

  [JsonPropertyName("churchAmount")]
  public decimal? ChurchAmount { get; set; }

  [JsonPropertyName("otherCharity")]
  public bool OtherCharity { get; set; }

  [JsonPropertyName("otherCharityAmount")]
  public decimal? OtherCharityAmount { get; set; }

  [JsonPropertyName("entertainmentMoney")]
  public bool EntertainmentMoney { get; set; }

  [JsonPropertyName("entertainmentAmount")]
  public decimal? EntertainmentAmount { get; set; }
#pragma warning restore CS1591
}
