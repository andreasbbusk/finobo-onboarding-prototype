# calculator engine

The refinancing calculator is our own (C13): a project of pure `decimal` arithmetic that references nothing of the platform, fed by a Director in Core and reached over HTTP through [`calculators`](calculators.md). Ids such as C16 resolve in [`decisions.md`](../../decisions.md). The diagrams show the flow and the conditions that decide the outcome; the rest is in the code.

## How it fits together

```mermaid
flowchart LR
    Calc["Onboarding calculation"] --> Dir["RefinancingDirector"]
    Sig["Signed-in route"] --> Svc["CalculatorsService"]
    Onb["Onboarding create-account"] --> Svc
    Svc --> Dir
    Dir -- "cannot calculate" --> NC["NotCalculable"]
    Dir --> Rates["Market rates"]
    Rates --> Bld["Builder"]
    Bld --> Steps["Steps"]
    Steps --> Fig["Figures"]
    Fig --> Ans["Answer"]
    Fig -- "every route" --> Store[("Stored run")]
```

Each caller reaches one Director. The Director refuses or asks the market for rates, the builder runs the steps, and the summary turns the result into whole-krone figures. Every route stores the run (C9, C10, C11); `POST /onboarding/calculate` stores the calculation it answered with rather than running the engine again.

## Where the code lives

```mermaid
flowchart LR
    Api["FinoboPlatform.Api"] --> Core["FinoboPlatform.Core"]
    Api --> Infra["FinoboPlatform.Infrastructure"]
    Infra --> Core
    Core --> Calc["FinoboPlatform.Calculator"]
```

The calculator project references only `System` assemblies, which a layering test pins, and bans clocks, randomness, environment and I/O by analyzer. Money is `decimal` everywhere, with no `double` (C1), and shared helpers replace repeated formulas (C3). The one `double` is in `Annuity.YearsToRepay`, which turns a stated payment into a term, a count of years and not money (C34).

## The Director: refuse or calculate

```mermaid
flowchart TD
    Req["Request: value, postcode, stated loans"] --> Dir["RefinancingDirector"]
    Dir --> Check{"Can it be calculated?"}
    Check -- "no" --> Refuse["NotCalculable, with a reason:<br/>no value, no postcode, no loans,<br/>a loan with no rate, more than 16 loans,<br/>a value out of range"]
    Check -- "yes" --> Fill["Fill other gaps with defaults<br/>and record each one"]
    Fill --> Rates["Ask the market for rates"]
    Rates --> Bld["Builder"]
    Bld --> Out["Calculated"]
```

A missing loan rate refuses, because no default gives a payment worth showing, and 0 % is a valid rate (C23). Every other gap takes a default and the audit records it (C8): a bank loan, variable rate, amortising, 25 years, 0 kr debt. A rate type and repayment are a gap only on a mortgage or bank loan: every other kind takes a variable rate and amortising from its category (`LoanCategoryFacts.RateTermsOf`), so the audit records nothing for them. The engine owns every range (C4). The loan rate is interest plus contribution, and nothing checks that the customer entered it that way (C22). New names are English (C2). The request validation admits only what the engine takes, so a refusal on either route is a defect: a 500 and a Sentry Issue.

A car, consumer, student or family loan states its monthly payment instead of a term. The current-payment step prices it at exactly that payment, and every other loan at the annuity or interest its terms schedule (C33). Such a loan reaches the engine with no term, so the audit records no default for one. The term that is stored and sent to HubSpot comes from `Annuity.YearsToRepay`: the months the payment takes to repay the debt at the loan's rate, rounded to the nearest whole year with a half year rounding up, and kept as worked out past 50 (C34). A payment no larger than the first month's interest, 0 kr included, never repays the loan, so the term is null and the loan is still calculated at that payment (C35).

## The property value and its source

```mermaid
flowchart LR
    Rtb["RTB value ladder"] --> Sig["Value and signal:<br/>avm, last_sale or public_valuation"]
    Sig --> Web["Web store: user_input if the customer<br/>corrected the value, else the signal"]
    Web --> P1["Calculation step and signed-in route:<br/>valueSource and the postcode in the body"]
    Web --> P2["Onboarding create-account:<br/>value, source and signal"]
    P1 --> Dir["RefinancingDirector"]
    P2 --> Dir
    P2 --> Stored["property_value.source,<br/>stored beside the run"]
```

A value always travels with its source (C12). The two calculating routes read the source from the body; create-account works it out from the stored estimate. An estimate with no known source counts as no value, so create-account skips the run. The calculation step stores the value and source it calculated with as the property's valuation, so the stored valuation and its run's input are the same.

## The uplift

```mermaid
flowchart TD
    P["Property value, source and postcode"] --> Take{"Entered by the customer?<br/>source user_input"}
    Take -- "no: avm, last_sale, public_valuation" --> None["No uplift"]
    Take -- "yes" --> Major{"Postcode on the<br/>major-city list?"}
    Major -- "yes" --> MC["13 %"]
    Major -- "no: unknown zone" --> Rest["8 %"]
    None --> Up["Uplifted value"]
    MC --> Up
    Rest --> Up
    Up --> Use["Free equity, the loan-to-value,<br/>the 80 % lending limit and the value sent to RTB"]
```

Only the customer's own estimate needs raising (C16). No planning-zone source exists, so every postcode off the major-city list is in one unknown zone at 8 % (C14). The uplifted value is what RTB prices at and what the limit uses (C17, C18), and the free equity and the loan-to-value are measured against it (C31).

## The rates

```mermaid
sequenceDiagram
    autonumber
    participant Dir as RefinancingDirector
    participant Src as Market source
    participant RTB as RTB rates
    Dir->>Src: uplifted value, total debt
    alt RTB switch off, or principal 0
        Src-->>Dir: configured rate
    else RTB switch on
        Src->>RTB: variable set
        alt it answers within the timeout
            Src-->>Dir: cheapest quote of the set
        else anything else
            Src-->>Dir: configured rate, one warning
        end
    end
```

The principal is the lesser of the debt and the 80 % limit (C18). The cheapest quote is the lowest interest plus contribution, and a contribution of 0 reads as missing data (C19). Any RTB failure gives the configured rate, never an error (C20). The switch is a setting, on in every environment (C21); the calls are in [`raadtilbolig`](../reference/raadtilbolig.md).

## The builder and the steps

```mermaid
flowchart TD
    Bld["Builder: property, loans, market, zones"] --> Twice{"A step replaced twice?"}
    Twice -- "yes" --> Fail["Build refuses"]
    Twice -- "no" --> Calc["Calculation, immutable"]
    Calc --> S1["1. Current payment of each loan:<br/>as stated, or from its terms"]
    S1 --> S2["2. Debt conversion at bond prices"]
    S2 --> S3["3. Property: uplifted value, lending limit"]
    S3 --> S4["4. Each profile: choose loans, new payment"]
    S4 --> Res["Result, then the summary"]
```

Each step is a replaceable strategy with a default, and the result names which ran, so a stored run says which rules produced it. A bond-price table with a repeated rate, or a price of 0 or less, is refused, and a real price applies to every loan that has one (C5). `RulesVersion` is bumped whenever a default changes a figure for an unchanged case (C36).

## The profiles

```mermaid
flowchart TD
    Moved["Loans that move, as new debt"] --> Hi["High risk: variable benchmark rate,<br/>10 years interest-only, then amortising"]
    Hi --> Pay["New payment = new loan + staying loans"]
    Pay --> Sav["Saving = today's payment less the new one,<br/>never below 0"]
```

The calculator offers the high-risk option only (C29). The engine keeps the low-risk `FixedAnnuityProfile`, a 30-year annuity at the fixed rate it takes in its constructor, but the builder does not register it. Each registered profile prices every loan by its own rule (C6) and chooses its own loans. There is no savings guarantee: the saving is the plain difference, or 0 (C15). Another product would be a new `RiskProfile` member (C7).

## Which loans move

```mermaid
flowchart TD
    L["Each loan, per profile"] --> Cheaper{"Cheaper to move?"}
    Cheaper -- "no" --> Stay["Stays at today's payment"]
    Cheaper -- "yes" --> Cand["Candidate"]
    Cand --> Fit{"In the best set that fits<br/>under 80 % of the uplifted value?"}
    Fit -- "no" --> Stay
    Fit -- "yes" --> Move["Moves into one new loan"]
    Move --> Pay["New payment = new loan + staying loans"]
    Stay --> Pay
    Pay -. "nothing moved" .-> Zero["Saving 0 kr"]
```

Whole loans only: the engine picks the set with the largest saving, and the earliest loan wins a tie (C26). Only mortgages that stay use room under the limit, and loans not secured on the property do not lower equity (C27).

## The figures

```mermaid
flowchart LR
    Cur["Current position"] --> F1["currentMonthlyPayment"]
    High["High profile"] --> F2["newMonthlyPayment"]
    High --> F3["monthlySavings"]
    F3 --> F4["yearlySavings<br/>12 months, up to the next 1,000"]
    High --> F5["debtReduction"]
    High --> F6["freeEquity"]
    High --> F7["loanToValue<br/>a fraction, 4 decimals"]
    High --> F8["currentLoanCount<br/>not stored"]
    High --> F9["newLoanCount<br/>not stored"]
```

The amounts are rounded once, in the summary, each to the nearest whole krone after the raw value is cut to 10 decimals. Yearly savings are then the monthly saving shown times 12, rounded up to the next 1,000, so the two always agree and 0 a month is 0 a year (C24). The loan-to-value is a fraction rounded by the same rule to 4 decimals, so `0.5735` means 57.35 % (C31). It is not the dashboard's `ltv`, which divides all debt by the latest valuation (D88). One result row stores the figures per run (C11), all but the loan counts: only the calculator responses carry those, so the onboarding result and `accept-economic-check` have none (C32).

| Figure | Meaning |
| --- | --- |
| `currentMonthlyPayment` | What all the loans cost a month today |
| `newMonthlyPayment` | The new loan's first monthly payment plus what the loans it leaves cost today (C30) |
| `monthlySavings` | Today's payment less the new payment, never below 0 |
| `yearlySavings` | `monthlySavings` as shown, times 12, rounded up to the next 1,000 |
| `debtReduction` | What the moved loans owe less the new principal, never below 0 |
| `freeEquity` | The uplifted value less the new debt and the secured debt that stays, never below 0 |
| `loanToValue` | The new debt and the secured debt that stays over the uplifted value, never capped, so above 1 when the debt exceeds the value; 0 also when the property had no value |
| `currentLoanCount` | Every loan the customer entered, of every category |
| `newLoanCount` | The loans that stay, plus 1 for the new loan when any loan moves, so the same as `currentLoanCount` when nothing moves |

## Settings

Every `Calculators:Refinancing` key is required except `BondPrices` and `RaadtilboligRatesTimeout`, and only the timeout has a default in code. A missing or invalid value stops the host at startup and the message names the key (`RequiredSetting`, `SettingRefusal`). `appsettings.json` holds the values below; `bicep/api.bicep` overrides the keys marked, per environment, as env vars with `__` for `:` (D115).

| Key | `appsettings.json` | Bicep |
| --- | --- | --- |
| `BenchmarkRatePercent` | 4 | `Calculators__Refinancing__BenchmarkRatePercent`, `'4'` in dev, staging and prod |
| `LendingLimitPercent` | 80 | not set |
| `UseRaadtilboligRates` | false | `Calculators__Refinancing__UseRaadtilboligRates`, from `refinancingMarkets` in `bicep/api.bicep` |
| `RaadtilboligRatesTimeout` | not set, so 3 s from `Timeouts.RaadtilboligRates`; must be above zero | not set |
| `BondPrices:<key>:RatePercent`, `Price` | none, so every price is par | not set |
| `Zones:MajorCityUpliftPercent` | 13 | not set |
| `Zones:UnknownUpliftPercent` | 8 | not set |
| `Zones:MajorCityPostcodes` | `1000-2999,5000-5270,8000-8270,9000-9220` | not set |

The configured benchmark rate is also the fallback whenever RTB is on and fails, which is why bicep sets it (C21). The postcode list is one comma-separated string, so one env var replaces the whole list.

## Changing it

- Add a loan type: add the member to `Calculator/Refinancing/Inputs/LoanCategory.cs`; the build then names the four `LoanCategoryFacts` switches that need an arm. Accepting it on the wire adds an entry in `Core/Modules/Calculators/Refinancing/LoanSpellings.cs` (C7).
- Add a risk profile: add the member to `Calculator/Refinancing/Profiles/RiskProfile.cs` and write an `ILoanProfile`, which takes its rate from `MarketAssumptions` or its constructor. A constructor rate must also reach the audited input, which stores the market and each step's class name only, or a stored run cannot be recomputed. The figures read only High, so another profile is in the result and not in the figures (C7).
- Switch the low-risk option back on: call `WithProfile(new FixedAnnuityProfile(ratePercent))` in `RefinancingDirector.cs`, with the rate from wherever the caller chooses. The fixed rate must also reach the audited input, and returning the option needs a figure, a response field and a stored column again (C29).
- Replace a rule: call `WithLoanSelection`, `WithProfile` or `WithBondPrices` in `RefinancingDirector.cs`. Other steps have no builder method yet.
- Add urban and rural zones once a planning-zone source exists: give `PropertyInput` the planning zone, set it in `RefinancingDirector.cs`, add the members to `Calculator/Refinancing/Inputs/PropertyZone.cs` and map the planning zone to them in `ZoneUplifts.ZoneOf`, after the major-city check, which nothing flags; the build then names the `ZoneUplifts` switch that needs an uplift setting for each (C14).
- Change a figure for an unchanged case: bump `RulesVersion` in `Calculator/Refinancing/RefinancingCalculation.cs` (C36).
- Add a rules module beside this one: the seam is `RefinancingResult.Sections`, always empty today. Start in `Calculator/Refinancing/RefinancingSection.cs`. Not built.
- Run two rule sets against each other: the Director builds one recipe today. Start in `RefinancingDirector.cs`. Not built.
- Add a valuation calculator: its own project folder beside `Refinancing/`, its own key in `Core/Modules/Calculators/CalculatorKeys.cs` and its own result table, because `create_calculator_run` writes only the refinancing row. Not built.
