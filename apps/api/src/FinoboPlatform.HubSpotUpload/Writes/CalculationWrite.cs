using System.Globalization;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>A calculation as a contact write.</summary>
internal static class CalculationWrite
{
    // Option values, not labels: HubSpot refuses the whole write over one it does not define.
    private const string Yes = "Ja";

    private const string No = "Nej";

    private const string WithRepayment = "Med afdrag";

    private const string WithoutRepayment = "Uden afdrag";

    private const string PrimaryLoanFixedRateOption = "Fast";

    private const string PrimaryLoanVariableRateOption = "Variabel";

    private const string MortgageRateTypeFixedOption = "Fastforrentet";

    private const string MortgageRateTypeVariableOption = "Variabel";

    private const string OtherOption = "Andet";

    private static readonly (string Category, string CountProperty, string SlotPrefix)[] SlottedLoanKinds =
    [
        (LoanCategories.CarLoan, ContactPropertyNames.CarLoanCount, ContactPropertyNames.CarLoanSlotPrefix),
        (LoanCategories.ConsumerLoan, ContactPropertyNames.ConsumerLoanCount, ContactPropertyNames.ConsumerLoanSlotPrefix),
        (LoanCategories.StudentLoan, ContactPropertyNames.StudentLoanCount, ContactPropertyNames.StudentLoanSlotPrefix),
        (LoanCategories.FamilyLoan, ContactPropertyNames.FamilyLoanCount, ContactPropertyNames.FamilyLoanSlotPrefix),
    ];

    /// <summary>The write of <paramref name="calculation"/> to the contact found by its email.</summary>
    internal static ContactWrite From(CalculationSubmission calculation)
    {
        var properties = new ContactProperties();

        var propertyValue = FormatWhenPositive(calculation.PropertyValue);

        AddProperty(properties, calculation.Property, propertyValue);
        AddFacts(properties, calculation.Property.Facts, propertyValue);
        AddResult(properties, calculation);
        AddPrimaryLoan(properties, PrimaryLoan(calculation.Loans));
        AddLoans(properties, calculation.Loans);
        AddGoals(properties, calculation.Goals);
        AddHousehold(properties, calculation);
        AddEconomy(properties, calculation.Economy);
        properties.Set(ContactPropertyNames.ConversionPoint, ContactWrite.ConversionPoint);

        return ContactWrite.For(calculation.Email, properties);
    }

    // The request carries one type and area, so the auto_ and kunde_ properties get the same value.
    private static void AddProperty(ContactProperties properties, EnrichedProperty property, string? propertyValue)
    {
        var zip = property.ZipCode.ToString(CultureInfo.InvariantCulture);

        properties.Set(ContactPropertyNames.Address, property.Address);
        properties.Set(ContactPropertyNames.Zip, zip);
        properties.Set(ContactPropertyNames.City, property.City);
        properties.Set(
            ContactPropertyNames.Company,
            string.IsNullOrWhiteSpace(property.Address) ? null : $"{property.Address}, {zip} {property.City}");
        properties.Set(ContactPropertyNames.AutoPropertyType, property.PropertyType);
        properties.Set(ContactPropertyNames.CustomerPropertyType, property.PropertyType);
        properties.Set(ContactPropertyNames.AutoSquareMeters, FormatWhenPositive(property.SquareMeters));
        properties.Set(ContactPropertyNames.CustomerSquareMeters, FormatWhenPositive(property.SquareMeters));
        properties.Set(ContactPropertyNames.CustomerPropertyValue, propertyValue);
        properties.Set(ContactPropertyNames.ResultPropertyValue, propertyValue);
    }

    // The public valuation stands for the property's value where the provider has one.
    private static void AddFacts(ContactProperties properties, PropertyFacts? facts, string? propertyValue)
    {
        var publicValuation = FormatWhenPositive(facts?.PublicValuation);

        properties.Set(ContactPropertyNames.AutoPropertyValue, publicValuation ?? propertyValue);
        properties.Set(ContactPropertyNames.ExternalPropertyValue, publicValuation ?? propertyValue);
        properties.Set(ContactPropertyNames.AutoLatestValuation, publicValuation);
        properties.Set(ContactPropertyNames.AutoLatestValuationDate, FirstOfJanuary(facts?.PublicValuationYear));
        properties.Set(
            ContactPropertyNames.AutoLatestSale,
            facts?.LastPurchaseDate is { } purchaseDate ? ContactDate.MidnightUtc(purchaseDate) : null);
        properties.Set(ContactPropertyNames.AutoConstructionYear, FirstOfJanuary(facts?.ConstructionYear));
    }

    private static string? FirstOfJanuary(int? year) => year is { } knownYear ? ContactDate.MidnightUtc(new DateOnly(knownYear, 1, 1)) : null;

    // A saving or debt reduction of 0 is a real result, so it is sent where an unknown 0 is not.
    private static void AddResult(ContactProperties properties, CalculationSubmission calculation)
    {
        var freeEquity = FormatWhenPositive(calculation.Figures.FreeEquity);
        var totalDebt = FormatWhenPositive(calculation.Loans.Sum(loan => loan.RemainingDebt));

        properties.Set(ContactPropertyNames.ExternalFreeEquity, freeEquity);
        properties.Set(ContactPropertyNames.FirstPropertyFreeEquity, freeEquity);
        properties.Set(ContactPropertyNames.ExternalTotalDebt, totalDebt);
        properties.Set(ContactPropertyNames.CustomerRemainingDebt, totalDebt);
        properties.Set(ContactPropertyNames.ExternalMonthlySavings, Format(calculation.Figures.MonthlySavings));
        properties.Set(ContactPropertyNames.ExternalYearlySavings, Format(calculation.Figures.YearlySavings));
        properties.Set(ContactPropertyNames.ResultDebtReduction, Format(calculation.Figures.DebtReduction));
    }

    private static void AddPrimaryLoan(ContactProperties properties, OnboardingLoan? loan)
    {
        if (loan is null)
        {
            return;
        }

        var rateType = PrimaryLoanRateTypeOption(loan.RateType);
        var interestRate = FormatAsFraction(loan.InterestRate);
        var termYears = FormatWhenKnown(loan.RemainingTermYears);

        properties.Set(ContactPropertyNames.ExternalMortgageRateType, rateType);
        properties.Set(ContactPropertyNames.AutoRateType, rateType);
        properties.Set(ContactPropertyNames.CustomerRateType, rateType);
        properties.Set(ContactPropertyNames.ExternalMortgageInterestRate, interestRate);
        properties.Set(ContactPropertyNames.CustomerInterestRate, interestRate);
        properties.Set(ContactPropertyNames.ExternalMortgageTermYears, termYears);
        properties.Set(ContactPropertyNames.CustomerTermYears, termYears);
    }

    // The properties describe a mortgage, so a loan of another kind stands in only when there is none.
    private static OnboardingLoan? PrimaryLoan(IEnumerable<OnboardingLoan> loans) =>
        loans.FirstOrDefault(loan => loan.Category == LoanCategories.Mortgage) ?? loans.FirstOrDefault();

    // A mortgage, car, consumer, student or family loan takes the slot of its place among the loans of its kind.
    private static void AddLoans(ContactProperties properties, IReadOnlyList<OnboardingLoan> loans)
    {
        var mortgages = OfCategory(loans, LoanCategories.Mortgage);

        // The count is a select with no 0 option.
        properties.Set(ContactPropertyNames.MortgageCount, FormatWhenPositive(mortgages.Count));

        foreach (var (index, mortgage) in mortgages.Index())
        {
            AddMortgage(properties, index + 1, mortgage);
        }

        AddBankLoans(properties, OfCategory(loans, LoanCategories.BankLoan));

        foreach (var (category, countProperty, slotPrefix) in SlottedLoanKinds)
        {
            AddLoansOfKind(properties, OfCategory(loans, category), countProperty, slotPrefix);
        }
    }

    // The first bank loan is the boliglån and the second fills banklan_1, so antal_banklan counts only the ones after the boliglån.
    private static void AddBankLoans(ContactProperties properties, List<OnboardingLoan> bankLoans)
    {
        properties.Set(ContactPropertyNames.HasHomeLoan, bankLoans.Count > 0 ? Yes : No);
        properties.Set(ContactPropertyNames.BankLoanCount, FormatWhenPositive(bankLoans.Count - 1));

        if (bankLoans.Count > 0)
        {
            AddHomeLoan(properties, bankLoans[0]);
        }

        if (bankLoans.Count > 1)
        {
            AddLoanSlot(properties, ContactPropertyNames.BankLoanSlotPrefix, 1, bankLoans[1], FormatWhenPositive(bankLoans[1].MonthlyPayment));
        }
    }

    private static List<OnboardingLoan> OfCategory(IReadOnlyList<OnboardingLoan> loans, string category) =>
        loans.Where(loan => loan.Category == category).ToList();

    // The count has a 0 option, but the request cannot tell a chosen 0 from an unasked one, so 0 is left out.
    // These kinds require their payment, so a payment of 0 is the customer's answer and is sent.
    private static void AddLoansOfKind(ContactProperties properties, List<OnboardingLoan> loans, string countProperty, string slotPrefix)
    {
        properties.Set(countProperty, FormatWhenPositive(loans.Count));

        foreach (var (index, loan) in loans.Index())
        {
            AddLoanSlot(properties, slotPrefix, index + 1, loan, FormatWhenKnown(loan.MonthlyPayment));
        }
    }

    // The contact's banklan and beregner_ slots have only a size, a rate and a payment.
    private static void AddLoanSlot(ContactProperties properties, string slotPrefix, int slot, OnboardingLoan loan, string? monthlyPayment)
    {
        properties.Set(ContactPropertyNames.LoanSlotDebt(slotPrefix, slot), FormatWhenPositive(loan.RemainingDebt));
        properties.Set(ContactPropertyNames.LoanSlotRate(slotPrefix, slot), FormatAsFraction(loan.InterestRate));
        properties.Set(ContactPropertyNames.LoanSlotMonthlyPayment(slotPrefix, slot), monthlyPayment);
    }

    private static void AddMortgage(ContactProperties properties, int slot, OnboardingLoan mortgage)
    {
        properties.Set(ContactPropertyNames.MortgageDebt(slot), FormatWhenPositive(mortgage.RemainingDebt));
        properties.Set(ContactPropertyNames.MortgageRate(slot), FormatAsFraction(mortgage.InterestRate));
        properties.Set(ContactPropertyNames.MortgageTerm(slot), FormatWhenKnown(mortgage.RemainingTermYears));
        properties.Set(ContactPropertyNames.MortgageMonthlyPayment(slot), FormatWhenPositive(mortgage.MonthlyPayment));
        properties.Set(ContactPropertyNames.MortgageRepayment(slot), RepaymentOption(mortgage.Repayment));
        properties.Set(ContactPropertyNames.MortgageRateType(slot), MortgageRateTypeOption(mortgage.RateType) ?? OtherOption);
        properties.Set(
            ContactPropertyNames.MortgageRefinancingDate(slot),
            mortgage.RefinancingDate is { } date ? ContactDate.MidnightUtc(date) : null);
        AddVariableRate(properties, slot, mortgage);

        // The contact has one note for every mortgage, so the last mortgage with one wins.
        properties.Set(ContactPropertyNames.MortgageNote, mortgage.Note);
    }

    private static void AddVariableRate(ContactProperties properties, int slot, OnboardingLoan mortgage)
    {
        if (mortgage.VariableSubtype is not { } subtype)
        {
            return;
        }

        var option = VariableRateOption(subtype);
        var otherText = mortgage.OtherVariableRateType ?? (option is null ? subtype : null);

        properties.Set(ContactPropertyNames.MortgageVariableRate(slot), option ?? OtherOption);
        properties.Set(ContactPropertyNames.MortgageOtherVariableRate(slot), otherText);
        properties.Set(ContactPropertyNames.MortgageOtherLoanType(slot), otherText);
    }

    private static void AddHomeLoan(ContactProperties properties, OnboardingLoan homeLoan)
    {
        properties.Set(ContactPropertyNames.HomeLoanDebt, FormatWhenPositive(homeLoan.RemainingDebt));
        properties.Set(ContactPropertyNames.HomeLoanRate, FormatAsFraction(homeLoan.InterestRate));
        properties.Set(ContactPropertyNames.HomeLoanTerm, FormatWhenKnown(homeLoan.RemainingTermYears));
        properties.Set(ContactPropertyNames.HomeLoanMonthlyPayment, FormatWhenPositive(homeLoan.MonthlyPayment));
        properties.Set(ContactPropertyNames.HomeLoanRepayment, RepaymentOption(homeLoan.Repayment));
        properties.Set(ContactPropertyNames.HomeLoanRateType, MortgageRateTypeOption(homeLoan.RateType));
        properties.Set(ContactPropertyNames.HomeLoanNote, homeLoan.Note);
    }

    // formal_kategorier is a multi-select, which HubSpot takes as its option values joined by ';'.
    private static void AddGoals(ContactProperties properties, IReadOnlyList<OnboardingGoal> goals)
    {
        properties.Set(
            ContactPropertyNames.PurposeCategories,
            string.Join(';', goals.Select(goal => PurposeCategoryOption(goal.Kind)).OfType<string>()));
        properties.Set(
            ContactPropertyNames.PurposeText,
            goals.FirstOrDefault(goal => goal.Kind == GoalKind.Other)?.FreeText);
    }

    // Both are selects whose options are the request's ranges exactly, so 0 children is an option and is sent.
    private static void AddHousehold(ContactProperties properties, CalculationSubmission calculation)
    {
        properties.Set(ContactPropertyNames.HouseholdAdults, Format(calculation.Adults));
        properties.Set(ContactPropertyNames.HouseholdChildren, Format(calculation.Children));
    }

    // Each part is optional on the request, so a 0 there is an answer and is sent, and an omitted one leaves the contact's.
    private static void AddEconomy(ContactProperties properties, HouseholdEconomy economy)
    {
        properties.Set(ContactPropertyNames.CurrentBank, economy.CurrentBank);
        properties.Set(
            ContactPropertyNames.FixedMonthlyExpenses,
            economy.FixedMonthlyExpenses is { } expenses ? Format(expenses) : null);
        AddSalary(
            properties, ContactPropertyNames.FirstAdultGrossSalary, ContactPropertyNames.FirstAdultNetSalary, economy.FirstAdultSalary);
        AddSalary(
            properties, ContactPropertyNames.SecondAdultGrossSalary, ContactPropertyNames.SecondAdultNetSalary, economy.SecondAdultSalary);
    }

    private static void AddSalary(ContactProperties properties, string grossName, string netName, MonthlySalary? salary)
    {
        if (salary is { } stated)
        {
            properties.Set(grossName, Format(stated.Gross));
            properties.Set(netName, Format(stated.Net));
        }
    }

    // formal_kategorier has no Andet, so other is left out of it.
    private static string? PurposeCategoryOption(GoalKind kind) =>
        kind switch
        {
            GoalKind.Renovation => "Renovere bolig",
            GoalKind.Investing => "Opsparing og investering",
            GoalKind.Room => "Få mere luft i økonomien",
            GoalKind.Purchase => "Større køb, fx en bil",
            GoalKind.Overview => "Overblik over min økonomi",
            GoalKind.Move => "Flytte eller købe bolig",
            _ => null,
        };

    // Without a stated repayment the engine prices the loan as amortising, so the option says so.
    private static string RepaymentOption(string? repayment) =>
        repayment == LoanRepayments.InterestOnly ? WithoutRepayment : WithRepayment;

    // The rentetype selects have no Andet, so a rate type without an option is left out.
    private static string? PrimaryLoanRateTypeOption(string? rateType) =>
        rateType switch
        {
            LoanRateTypes.Fixed => PrimaryLoanFixedRateOption,
            LoanRateTypes.Variable => PrimaryLoanVariableRateOption,
            _ => null,
        };

    // boliglan_lanetype has the same options, so the home loan takes this too.
    private static string? MortgageRateTypeOption(string? rateType) =>
        rateType switch
        {
            LoanRateTypes.Fixed => MortgageRateTypeFixedOption,
            LoanRateTypes.Variable => MortgageRateTypeVariableOption,
            _ => null,
        };

    // A subtype missing here has no option of its own, so it goes as Andet and names itself in the text.
    private static string? VariableRateOption(string subtype) =>
        subtype switch
        {
            LoanVariableSubtypes.FKort => "F-kort",
            LoanVariableSubtypes.F1 => "F1",
            LoanVariableSubtypes.F3 => "F3",
            LoanVariableSubtypes.F5 => "F5",
            LoanVariableSubtypes.RenteMax => "Rentemax",
            LoanVariableSubtypes.Other => OtherOption,
            _ => null,
        };

    // A 0 means unknown, so it is left out rather than overwrite a figure the contact holds.
    private static string? FormatWhenPositive(decimal? number) => number > 0 ? Format(number.Value) : null;

    // The rate properties carry HubSpot's percentage hint, which stores 4.5 % as 0.045.
    private static string FormatAsFraction(decimal percent) => Format(Percent.AsFraction(percent));

    // Null is left out, as a property is never cleared, while 0 years or 0 kr is a real derived term or stated payment.
    private static string? FormatWhenKnown(decimal? number) => number is { } known ? Format(known) : null;

    // G29 drops trailing zeros. A rate comes here directly, as 0 % is a real rate.
    private static string Format(decimal number) => number.ToString("G29", CultureInfo.InvariantCulture);
}
