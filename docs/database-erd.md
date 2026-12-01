# Database ERD

The diagrams are generated from the local `postgres` database, schema
`platform`, after the schema runner has applied its scripts.

Each diagram is one parent table and the tables with a foreign key to it.
Only those links are drawn, so the lines stay a star. A new foreign key
is added under the table it references. A table that points at two parents
is drawn in both diagrams.

`pnpm dev:infra` and `pnpm dev:reset` regenerate these files after they
apply the schema. To regenerate without applying the schema again:

```bash
./scripts/generate-database-erd.sh
```

`person.auth_user_id` has no foreign key in this schema. A later script
drops the local `auth.users` stand-in when the connecting role owns it.

## Contents

- [person](#person)
- [property](#property)
- [calculator_run](#calculator_run)
- [household](#household)
- [loan](#loan)
- [Tables without foreign keys](#tables-without-foreign-keys)

## person

Tables with a foreign key to `person`. `household_invite` is also shown under `household`. `loan_person` is also shown under `loan`. `property_person` is also shown under `property`.

```mermaid
erDiagram
    direction LR
    person {
        uuid id PK
        uuid auth_user_id
        text first_name
        text last_name
        text address
        integer zip_code
        text city
        text email
        text phone
        timestamptz created_at
        timestamptz updated_at
        uuid household_id FK
        boolean is_child
        boolean is_part_time
        date date_of_birth
        text job_title
        date hired_on
        timestamptz phone_confirmed_at
        timestamptz onboarding_completed_at
        timestamptz sessions_valid_from
        timestamptz claim_expires_at
        text current_bank
    }
    auth_flow {
        uuid id PK
        text kind
        uuid person_id FK
        text subject
        text secret_hash
        integer attempts
        timestamptz expires_at
        timestamptz created_at
        text continuation_token
    }
    calculator_run {
        uuid id PK
        uuid person_id FK
        text calculator_key
        timestamptz created_at
    }
    consent_event {
        uuid id PK
        uuid person_id FK
        text consent_type
        boolean granted
        text source
        text policy_version
        text consent_text
        timestamptz created_at
    }
    economy {
        uuid id PK
        uuid person_id FK
        timestamptz created_at
        numeric(12,2) gross_income_monthly
        numeric(12,2) net_income_monthly
    }
    goal {
        uuid id PK
        uuid person_id FK
        text kind
        text free_text
        timestamptz created_at
        timestamptz deleted_at
    }
    household_invite {
        uuid id PK
        uuid household_id FK
        uuid invited_by_person_id FK
        uuid invited_person_id FK
        text token_hash
        timestamptz expires_at
        timestamptz accepted_at
        timestamptz revoked_at
        timestamptz created_at
        timestamptz mailed_at
    }
    loan_person {
        uuid loan_id PK,FK
        uuid person_id PK,FK
    }
    property_person {
        uuid property_id PK,FK
        uuid person_id PK,FK
    }
    person ||--o{ auth_flow : "person_id"
    person ||--o{ calculator_run : "person_id"
    person ||--o{ consent_event : "person_id"
    person ||--o{ economy : "person_id"
    person ||--o{ goal : "person_id"
    person ||--o{ household_invite : "invited_by_person_id"
    person ||--o{ household_invite : "invited_person_id"
    person ||--o{ loan_person : "person_id"
    person ||--o{ property_person : "person_id"
```

## property

Tables with a foreign key to `property`. `property_person` is also shown under `person`.

```mermaid
erDiagram
    direction LR
    property {
        uuid id PK
        text property_type
        integer square_meters
        text address
        integer zip_code
        text city
        timestamptz created_at
        timestamptz updated_at
        text deleted_reason
        timestamptz deleted_at
    }
    loan {
        uuid id PK
        uuid property_id FK
        text category
        text rate_type
        numeric(10,4) interest_rate
        integer remaining_term_years
        numeric(12,2) remaining_debt
        text note
        timestamptz created_at
        timestamptz updated_at
        text deleted_reason
        timestamptz deleted_at
        text repayment
        numeric(14,2) monthly_payment
    }
    property_person {
        uuid property_id PK,FK
        uuid person_id PK,FK
    }
    property_value {
        uuid id PK
        uuid property_id FK
        numeric(12,2) value
        text source
        timestamptz created_at
    }
    property |o--o{ loan : "property_id"
    property ||--o{ property_person : "property_id"
    property ||--o{ property_value : "property_id"
```

## calculator_run

Tables with a foreign key to `calculator_run`.

```mermaid
erDiagram
    direction LR
    calculator_run {
        uuid id PK
        uuid person_id FK
        text calculator_key
        timestamptz created_at
    }
    calculator_audit {
        uuid run_id PK,FK
        jsonb input
        jsonb output
    }
    calculator_result_refinancing {
        uuid run_id PK,FK
        text rules_version
        numeric(14,2) current_monthly_payment
        numeric(14,2) new_monthly_payment
        numeric(14,2) monthly_savings
        numeric(14,2) yearly_savings
        numeric(14,2) debt_reduction
        numeric(14,2) free_equity
        numeric loan_to_value
    }
    calculator_run ||--o| calculator_audit : "run_id"
    calculator_run ||--o| calculator_result_refinancing : "run_id"
```

## household

Tables with a foreign key to `household`. `household_invite` is also shown under `person`.

```mermaid
erDiagram
    direction LR
    household {
        uuid id PK
        timestamptz created_at
        numeric(12,2) fixed_monthly_expenses
    }
    household_invite {
        uuid id PK
        uuid household_id FK
        uuid invited_by_person_id FK
        uuid invited_person_id FK
        text token_hash
        timestamptz expires_at
        timestamptz accepted_at
        timestamptz revoked_at
        timestamptz created_at
        timestamptz mailed_at
    }
    person {
        uuid id PK
        uuid auth_user_id
        text first_name
        text last_name
        text address
        integer zip_code
        text city
        text email
        text phone
        timestamptz created_at
        timestamptz updated_at
        uuid household_id FK
        boolean is_child
        boolean is_part_time
        date date_of_birth
        text job_title
        date hired_on
        timestamptz phone_confirmed_at
        timestamptz onboarding_completed_at
        timestamptz sessions_valid_from
        timestamptz claim_expires_at
        text current_bank
    }
    household ||--o{ household_invite : "household_id"
    household |o--o{ person : "household_id"
```

## loan

Tables with a foreign key to `loan`. `loan_person` is also shown under `person`.

```mermaid
erDiagram
    direction LR
    loan {
        uuid id PK
        uuid property_id FK
        text category
        text rate_type
        numeric(10,4) interest_rate
        integer remaining_term_years
        numeric(12,2) remaining_debt
        text note
        timestamptz created_at
        timestamptz updated_at
        text deleted_reason
        timestamptz deleted_at
        text repayment
        numeric(14,2) monthly_payment
    }
    loan_person {
        uuid loan_id PK,FK
        uuid person_id PK,FK
    }
    mortgage_loan {
        uuid loan_id PK,FK
        text variable_subtype
        text other_variable_rate_type
        timestamptz refinancing_date
    }
    loan ||--o{ loan_person : "loan_id"
    loan ||--o| mortgage_loan : "loan_id"
```

## Tables without foreign keys

```mermaid
erDiagram
    direction TB
    bank {
        text name PK
        text hubspot_value
        timestamptz updated_at
    }
    consent_policy_version {
        uuid id PK
        text policy_version
        timestamptz effective_from
        timestamptz created_at
        text created_by
        timestamptz updated_at
        text updated_by
        text change_reason
        timestamptz cancelled_at
        text cancelled_by
    }
    finobo_consultant {
        uuid id PK
        text email
        text hubspot_owner_id
        text first_name
        text last_name
        date active_from
        date inactive_from
        text photo
    }
    meeting_booking {
        uuid id PK
        text email_key
        timestamptz starts_at
        text status
        timestamptz lease_expires_at
        smallint http_status
        timestamptz created_at
        timestamptz resolved_at
        timestamptz expires_at
        timestamptz ends_at
        uuid consultant_id
        text calendar_event_id
    }
    meeting_closed_day {
        date day PK
        text name
        timestamptz created_at
    }
    property_enrichment_cache {
        uuid id PK
        text address
        text bbr_number
        jsonb property_data
        timestamptz created_at
        timestamptz expires_at
    }
    service_token {
        uuid id PK
        text name
        text purpose
        text token_hash
        timestamptz created_at
        timestamptz expires_at
        timestamptz revoked_at
        timestamptz last_used_at
    }
```
