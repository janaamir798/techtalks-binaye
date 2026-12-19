# Technical Design Document (TDD) — Binaye

**TechTalks | Software Engineering Internship — November 2026**
**Document type:** TDD · **Status:** Final · **Version:** 1.1

> **Purpose**
> Describe **how** the Binaye MVP defined in PRD v1.1 is implemented: architecture, data model, interfaces, security controls, failure handling, testing and deployment.

---

## Document Control

| Field | Response |
|---|---|
| Project name | Binaye |
| Development track | ASP.NET |
| Author and developer | Jana Alamir: all requirements (R1 to R5), API, React app, tests, CI and deployment. The project was planned for two people and completed solo after the team changed (see the PRD, Document Control). |
| TDD version | 1.1 |
| Last updated | 2026-12-19 |
| PRD reference | Binaye PRD v1.1 (`docs/Binaye_PRD.md` in `techtalks-binaye`) |
| Review status | Final |

### Executive Technical Summary

Binaye is a React single-page application that calls an ASP.NET Core Web API over HTTPS, using JSON and JWT bearer authentication. The API is one deployable application organized in layers (controllers → services → EF Core), and it stores all data in one SQL Server database. Receipt photos are stored on the server's file system outside the public web folder and are served only through an authorized endpoint. The core of the design is an **append-only ledger**: every charge, payment and correction is an immutable entry, and an apartment's balance is always the sum of its entries. This makes rounding, partial payments and reversals exact and traceable. A single API and a single relational database are the simplest design that gives the MVP the transactions and constraints its money rules need.

### Requirements Traceability

| PRD ID | Requirement / workflow | Proposed component(s) | Test reference |
|---|---|---|---|
| R1 | Building, apartments, cost shares and invitations | `AuthController`, `ApartmentsController`, `ApartmentService`, `InvitationService` | T-01, T-07 |
| R2 | Expense entry with receipt photos | `ExpensesController`, `ExpenseService`, `ReceiptStorage` | T-02, T-08 |
| R3 | Monthly dues generation split by share | `PeriodsController`, `DuesService`, `ShareSplitter` | T-03, T-04, T-09 |
| R4 | Payments, partial payments and reversals | `PaymentsController`, `LedgerService` | T-05, T-10 |
| R5 | Resident balances and statement | `StatementsController`, `StatementService`, `PaymentAllocator` | T-06, T-11 |
| Main journey | PRD Section 6 acceptance test | All of the above | T-12 |

---

## 1. Technology Stack

| Layer | Technology / version | Responsibility | Justification |
|---|---|---|---|
| Frontend / UI | React 18 + Vite, React Router, Axios | Treasurer and resident screens | Required by the chosen track variant; Vite gives a fast, simple build. |
| Backend / API | ASP.NET Core Web API on .NET 8 (LTS) | Business logic, validation, authorization, REST endpoints | ASP.NET track; .NET 8 is a long-term-support release and is already installed on the development machine, so no toolchain upgrade is needed within the deadline. |
| Database | SQL Server 2022 (Express or LocalDB for development) | Primary data storage | Relational data with strong constraints and transactions, native to the .NET stack. |
| ORM / database access | Entity Framework Core 8 (code-first migrations) | Data access, migrations, global query filters | Standard in ASP.NET; migrations make the schema reproducible on any machine. |
| Authentication | ASP.NET Core Identity (password hashing) + JWT bearer tokens | Accounts, login, roles | Identity provides secure password storage; JWT fits a separate React client. |
| File storage | Server file system folder outside `wwwroot` | Receipt photos | Simplest option for the MVP; access goes through an authorized endpoint. |
| Background processing | None | — | All MVP operations are short and synchronous. |
| Hosting / deployment | Local development; evaluation deployment on **Azure for Students**: Azure App Service (Linux, .NET 8, **B1**, Always On) serving both the API and the built React app, plus an **Azure SQL Database (Free edition, 32 MB)** | Evaluation environment that TechTalks opens on their own | One URL and one deployment; B1 + Always On so the site answers without anyone warming it up. See §10.2 "Deployment on Azure for Students". |
| Testing / CI | xUnit, `WebApplicationFactory` integration tests, GitHub Actions | Automated verification on every push and pull request | Standard .NET testing tools; CI shows at once when a change breaks something. |

**Key alternative considered:** ASP.NET Core MVC with server-rendered Razor views. Not selected because the project needs a separate React client and a clean REST API that could later serve a mobile app.
**External dependencies:** None. No third-party APIs or paid services.
**Track alignment:** The backend, data access and authentication all use ASP.NET Core and the .NET ecosystem. React is used only for the presentation layer.

---

## 2. System Architecture

### 2.1 Architecture Diagram

![Architecture diagram](architecture.png)

```mermaid
flowchart LR
  subgraph Client["Browser"]
    UI["React SPA<br/>(Treasurer & Resident screens)"]
  end
  subgraph API["ASP.NET Core Web API — authentication boundary"]
    MW["JWT authentication +<br/>role / building authorization"]
    C["Controllers<br/>Auth · Apartments · Expenses · Periods<br/>Payments · Statements"]
    S["Services<br/>ApartmentService · InvitationService · ExpenseService<br/>DuesService (ShareSplitter) · LedgerService<br/>StatementService (PaymentAllocator)"]
    D["EF Core DbContext<br/>(global filter by BuildingId)"]
  end
  DB[("SQL Server")]
  FS[["Receipt folder<br/>(outside wwwroot)"]]
  UI -- "HTTPS JSON + Bearer JWT" --> MW --> C --> S --> D -- "SQL (transactions)" --> DB
  S -- "save / read files" --> FS
  D -- "rows" --> S -- "DTOs" --> C -- "JSON / file stream" --> UI
```

### 2.2 Component Responsibilities

| Component | Responsibility | Inputs / dependencies | Outputs / connected components |
|---|---|---|---|
| React SPA | Login, forms, statements and dashboards; stores the JWT in memory | User actions; API base URL | HTTPS requests to the API |
| Authentication middleware | Validates the JWT, loads `UserId`, `Role`, `BuildingId` and `ApartmentId` claims | Bearer token | Authenticated user context for controllers |
| Controllers | HTTP routing, request validation, role checks, mapping to DTOs | HTTP requests | Calls to services; JSON responses |
| Services | Business rules: share splitting, period closing, payment limits, reversals, statements | Validated commands; DbContext; ReceiptStorage | Database changes inside transactions; result DTOs |
| `ShareSplitter` | Pure function: splits an amount in cents by share units using the largest-remainder method | Amount, list of (apartment, units, number) | List of (apartment, cents) that sums exactly to the amount |
| `PaymentAllocator` | Pure function: applies payments to the oldest unpaid month first, for display | Ledger entries of one apartment | Paid / Partially paid / Unpaid status per month |
| EF Core DbContext | Data access, migrations, global query filter by `BuildingId` | Entities | SQL queries |
| SQL Server | Stores all data; enforces keys, unique indexes and check constraints | SQL | Rows |
| Receipt folder | Stores uploaded receipt images under random file names | Validated image bytes | Files streamed through `GET /api/expenses/{id}/receipt` |

### 2.3 Primary Request / Data Flow

Example: the treasurer generates November dues (`POST /api/periods/2026-11/generate-dues`).

1. The React app sends the request with the treasurer's JWT.
2. The authentication middleware validates the token. The `[Authorize(Roles = "Treasurer")]` policy rejects any other role, and the building ID is taken from the token, never from the request.
3. The controller validates the period format (`yyyy-MM`).
4. `DuesService` loads the period and checks that it is **Open** and has at least one active expense. It loads the building's active apartments and their share units, and `ShareSplitter` splits each expense to the cent.
5. In one database transaction, the service inserts one **Charge** ledger entry per apartment per expense and changes the period to **Closed** (protected by a row-version concurrency token and unique indexes).
6. The API returns `200` with the charge total per apartment, or an error (`409` already closed, `422` no expenses). The React app shows the result.

### 2.4 Architecture Boundaries

- **In-process vs external components:** All API code runs in one ASP.NET Core process. SQL Server and the receipt folder are external to it. The React app runs in the browser.
- **State ownership:** The database owns all business state. The API is stateless (no server sessions). The client holds only the JWT and UI state.
- **Assumptions:** One user belongs to exactly one building. Amounts are in US dollars only. Fewer than 100 apartments per building.
- **Deliberately excluded complexity:** No microservices, message broker, caching layer, cloud blob storage, refresh tokens or background jobs.

---

## 3. Data Model & Entity–Relationship Diagram (ERD)

### 3.1 ER Diagram

![ER diagram](erd.png)

```mermaid
erDiagram
  BUILDING ||--o{ APARTMENT : has
  BUILDING ||--o{ APP_USER : "has members"
  APARTMENT |o--o{ APP_USER : "resident of"
  APARTMENT ||--o{ INVITATION : "invited via"
  BUILDING ||--o{ BILLING_PERIOD : has
  BILLING_PERIOD ||--o{ EXPENSE : contains
  APARTMENT ||--o{ LEDGER_ENTRY : "charged / pays"
  EXPENSE |o--o{ LEDGER_ENTRY : "split into charges"
  BILLING_PERIOD |o--o{ LEDGER_ENTRY : "charged in"
  LEDGER_ENTRY |o--o| LEDGER_ENTRY : reverses

  BUILDING { uniqueidentifier Id PK
    nvarchar Name
    nvarchar City
    datetime2 CreatedAt }
  APP_USER { uniqueidentifier Id PK
    nvarchar Email UK
    nvarchar FullName
    nvarchar Role
    uniqueidentifier BuildingId FK
    uniqueidentifier ApartmentId FK "null for treasurer" }
  APARTMENT { uniqueidentifier Id PK
    uniqueidentifier BuildingId FK
    nvarchar Number "UK per building"
    int ShareUnits
    nvarchar OccupantType
    bit IsActive }
  INVITATION { uniqueidentifier Id PK
    uniqueidentifier ApartmentId FK
    varbinary TokenHash UK
    datetime2 ExpiresAt
    datetime2 UsedAt }
  BILLING_PERIOD { uniqueidentifier Id PK
    uniqueidentifier BuildingId FK
    int Year
    int Month
    nvarchar Status
    datetime2 ClosedAt
    rowversion RowVersion }
  EXPENSE { uniqueidentifier Id PK
    uniqueidentifier BuildingId FK
    uniqueidentifier BillingPeriodId FK
    nvarchar Category
    nvarchar Vendor
    bigint AmountCents
    date ExpenseDate
    nvarchar ReceiptFileName
    nvarchar Status
    nvarchar ReversalReason }
  LEDGER_ENTRY { uniqueidentifier Id PK
    uniqueidentifier BuildingId FK
    uniqueidentifier ApartmentId FK
    nvarchar EntryType
    bigint AmountCents "signed"
    uniqueidentifier ExpenseId FK
    uniqueidentifier BillingPeriodId FK
    uniqueidentifier ReversesEntryId FK "UK"
    uniqueidentifier ClientRequestId "UK"
    nvarchar Description
    date EntryDate }
```

### 3.2 Entity Catalog

| Entity / collection | Purpose | Key attributes | Relationships |
|---|---|---|---|
| Building | The one building a treasurer manages | Name, City | Has apartments, users, periods, expenses |
| AppUser (ASP.NET Identity user) | Login account for a treasurer or resident | Email, FullName, Role, BuildingId, ApartmentId | Belongs to one building; residents link to one apartment |
| Apartment | A unit that pays a share of expenses | Number, ShareUnits, OccupantType, IsActive | Belongs to a building; has ledger entries and invitations |
| Invitation | Single-use link that lets a resident join an apartment | TokenHash, ExpiresAt, UsedAt | Belongs to an apartment |
| BillingPeriod | A month that is Open (accepting expenses) or Closed (dues generated) | Year, Month, Status, RowVersion | Belongs to a building; contains expenses |
| Expense | A building cost with optional receipt | Category, Vendor, AmountCents, ExpenseDate, Status | Belongs to a period; split into charge entries |
| LedgerEntry | Immutable money movement for one apartment: Charge, Payment or Reversal | EntryType, signed AmountCents, ReversesEntryId | Belongs to an apartment; optionally linked to an expense, a period and a reversed entry |

### 3.3 Data Lifecycle

- **Create:** The building and treasurer account are created together at registration. Apartments, invitations, expenses and payments are created by the treasurer. Charge entries are created only by dues generation.
- **Update:** Only non-financial fields change: apartment occupant type, apartment `ShareUnits` (affects future months only), invitation `UsedAt`, period `Status` (Open → Closed, once) and expense `Status` (Active → Reversed, once).
- **Archive / delete:** Financial records (`Expense`, `LedgerEntry`, closed `BillingPeriod`) are **never deleted or edited**. Mistakes are corrected with Reversal entries. An apartment with ledger entries cannot be deleted, only deactivated (`IsActive = false`), and deactivated apartments receive no new charges. Renaming or deleting a building is out of scope for the MVP.
- **Audit history:** Every financial row stores `CreatedByUserId` and `CreatedAt`. Reversals also store the reason and link to the reversed entry, so the full history of each balance can be reconstructed.

---

## 4. Database Schema & Data Integrity

All IDs are `uniqueidentifier` (GUID) generated by the application. All timestamps are `datetime2` in UTC. Money is stored as **`bigint` cents** to avoid decimal rounding problems.

### 4.1 Table: `Buildings`

**Purpose:** The building managed by the treasurer (R1).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | Building identifier |
| `Name` | nvarchar(100) | Yes | none | Building name |
| `City` | nvarchar(60) | Yes | none | City or area (no full address needed) |
| `CreatedAt` | datetime2 | Yes | default `SYSUTCDATETIME()` | Creation time |

**Relationships and delete behavior:** Parent of apartments, users, periods, expenses and ledger entries (`ON DELETE RESTRICT`).
**Indexes and uniqueness:** PK only.
**Validation:** Name 2–100 characters.
**Example record (synthetic):** `{ Name: "Test Building", City: "Zahle" }`

### 4.2 Table: `AspNetUsers` (Identity, extended)

**Purpose:** Treasurer and resident accounts (R1, R5).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | User identifier |
| `Email` | nvarchar(256) | Yes | unique (normalized) | Login email |
| `PasswordHash` | nvarchar(max) | Yes | Identity-managed | Hashed password (never plain text) |
| `FullName` | nvarchar(100) | Yes | none | Display name |
| `Role` | nvarchar(20) | Yes | check in (`Treasurer`, `Resident`) | User role |
| `BuildingId` | uniqueidentifier | Yes | FK → Buildings | The user's building |
| `ApartmentId` | uniqueidentifier | No | FK → Apartments | Required for residents, null for the treasurer |

**Relationships and delete behavior:** `BuildingId` and `ApartmentId` are `RESTRICT`.
**Indexes and uniqueness:** Unique normalized email (Identity); index on `BuildingId`.
**Validation:** Check constraint: `Role = 'Resident'` requires `ApartmentId IS NOT NULL`; `Role = 'Treasurer'` requires `ApartmentId IS NULL`. Passwords have at least 8 characters with a letter and a digit (Identity options).

### 4.3 Table: `Apartments`

**Purpose:** Units that share expenses (R1, R3).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | Apartment identifier |
| `BuildingId` | uniqueidentifier | Yes | FK → Buildings | Owning building |
| `Number` | nvarchar(10) | Yes | unique with `BuildingId` | Apartment label, for example "A" or "3B" |
| `ShareUnits` | int | Yes | check `BETWEEN 1 AND 100` | Weight used to split expenses |
| `OccupantType` | nvarchar(10) | Yes | check in (`Owner`, `Tenant`) | Who lives there |
| `IsActive` | bit | Yes | default 1 | Inactive apartments get no new charges |
| `CreatedAt` | datetime2 | Yes | default | Creation time |

**Relationships and delete behavior:** `RESTRICT` delete when ledger entries exist; deactivate instead.
**Indexes and uniqueness:** Unique (`BuildingId`, `Number`).
**Validation:** `Number` 1–10 characters; `ShareUnits` is a whole number from 1 to 100.
**Example record (synthetic):** `{ Number: "A", ShareUnits: 1, OccupantType: "Owner" }`

### 4.4 Table: `Invitations`

**Purpose:** Single-use resident invitation links (R1).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | Invitation identifier |
| `ApartmentId` | uniqueidentifier | Yes | FK → Apartments | Target apartment |
| `TokenHash` | varbinary(32) | Yes | unique | SHA-256 hash of the random token (the token itself is never stored) |
| `ExpiresAt` | datetime2 | Yes | none | Creation time + 7 days |
| `UsedAt` | datetime2 | No | none | Set when the invitation is accepted |
| `CreatedByUserId` | uniqueidentifier | Yes | FK → AspNetUsers | Treasurer who created it |

**Relationships and delete behavior:** `CASCADE` from apartments is not used; `RESTRICT`.
**Indexes and uniqueness:** Unique `TokenHash`.
**Validation:** The token is 32 random bytes, Base64URL-encoded in the link.

### 4.5 Table: `BillingPeriods`

**Purpose:** Monthly periods that are charged once (R2, R3).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | Period identifier |
| `BuildingId` | uniqueidentifier | Yes | FK → Buildings | Owning building |
| `Year` | int | Yes | check `BETWEEN 2024 AND 2100` | Year |
| `Month` | int | Yes | check `BETWEEN 1 AND 12` | Month |
| `Status` | nvarchar(10) | Yes | check in (`Open`, `Closed`) | Closed after dues generation |
| `ClosedAt` | datetime2 | No | none | When dues were generated |
| `ClosedByUserId` | uniqueidentifier | No | FK → AspNetUsers | Who generated dues |
| `RowVersion` | rowversion | Yes | concurrency token | Prevents two simultaneous closings |

**Relationships and delete behavior:** `RESTRICT`.
**Indexes and uniqueness:** Unique (`BuildingId`, `Year`, `Month`).
**Validation:** A period is created automatically (Open) the first time an expense is recorded in that month.

### 4.6 Table: `Expenses`

**Purpose:** Building costs with receipts (R2).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | Expense identifier |
| `BuildingId` | uniqueidentifier | Yes | FK → Buildings | Owning building |
| `BillingPeriodId` | uniqueidentifier | Yes | FK → BillingPeriods | Month the expense belongs to |
| `Category` | nvarchar(20) | Yes | check in (`Cleaning`, `Elevator`, `WaterPump`, `Diesel`, `Repairs`, `Other`) | Spending category |
| `Vendor` | nvarchar(100) | Yes | none | Who was paid |
| `Description` | nvarchar(250) | No | none | Details |
| `AmountCents` | bigint | Yes | check `> 0 AND <= 10000000` | Amount in cents (max $100,000) |
| `ExpenseDate` | date | Yes | none | Date of the expense; defines the period |
| `ReceiptFileName` | nvarchar(64) | No | none | Random server file name, not the uploaded name |
| `Status` | nvarchar(10) | Yes | check in (`Active`, `Reversed`) | Reversed expenses are excluded |
| `ReversalReason` | nvarchar(200) | No | required when `Reversed` | Why it was reversed |
| `ReversedByUserId` / `ReversedAt` | uniqueidentifier / datetime2 | No | FK / none | Who reversed it, and when |
| `CreatedByUserId` / `CreatedAt` | uniqueidentifier / datetime2 | Yes | FK / default | Audit |

**Relationships and delete behavior:** `RESTRICT`; never deleted.
**Indexes and uniqueness:** Index (`BillingPeriodId`, `Status`) for dues generation; index (`BuildingId`, `ExpenseDate`) for spending by category.
**Example record (synthetic):** `{ Category: "Cleaning", Vendor: "Clean Co.", AmountCents: 10000, ExpenseDate: "2026-11-05" }`

### 4.7 Table: `LedgerEntries`

**Purpose:** Immutable money movements per apartment; the source of every balance (R3, R4, R5).

| Field | Data type | Required? | Key / constraint | Description |
|---|---|---|---|---|
| `Id` | uniqueidentifier | Yes | PK | Entry identifier |
| `BuildingId` | uniqueidentifier | Yes | FK → Buildings | For isolation filters |
| `ApartmentId` | uniqueidentifier | Yes | FK → Apartments | Apartment affected |
| `EntryType` | nvarchar(10) | Yes | check in (`Charge`, `Payment`, `Reversal`) | Kind of entry |
| `AmountCents` | bigint | Yes | check `<> 0` | Signed: positive increases the amount owed, negative decreases it |
| `BillingPeriodId` | uniqueidentifier | No | FK | Set for charges (and their reversals) |
| `ExpenseId` | uniqueidentifier | No | FK → Expenses | Set for charges (and their reversals) |
| `ReversesEntryId` | uniqueidentifier | No | FK → LedgerEntries, unique (filtered: not null) | The entry this one cancels |
| `PaymentMethod` | nvarchar(15) | No | check in (`Cash`, `BankTransfer`) | Required for payments |
| `ClientRequestId` | uniqueidentifier | No | unique (filtered: not null) | Idempotency key sent by the client for payments |
| `Description` | nvarchar(200) | Yes | none | Shown in the statement (expense name or reversal reason) |
| `EntryDate` | date | Yes | none | Business date |
| `CreatedByUserId` / `CreatedAt` | uniqueidentifier / datetime2 | Yes | FK / default | Audit |

**Relationships and delete behavior:** `RESTRICT` everywhere; entries are never updated or deleted (enforced in `LedgerService`, which has no update or delete methods, and by a database trigger that rejects `UPDATE` and `DELETE` on this table).
**Indexes and uniqueness:**
- Index (`ApartmentId`, `EntryDate`) for statements and balances
- Unique filtered index (`ExpenseId`, `ApartmentId`) `WHERE EntryType = 'Charge'`, so an expense can be charged to an apartment only once
- Unique filtered index on `ReversesEntryId`, so an entry can be reversed only once
- Unique filtered index on `ClientRequestId`, so duplicate payment submissions are not recorded twice

**Validation:** `Charge` > 0 with `ExpenseId` set; `Payment` < 0 with `PaymentMethod` set; `Reversal` has `ReversesEntryId` set and the opposite amount of the reversed entry.
**Example records (synthetic):** Charge `+3334` (apartment A, cleaning expense), Payment `−2000`, giving a balance of `1334` cents = $13.34.

### 4.8 Cross-Entity Integrity Rules

| Rule | Enforcement mechanism | Failure behavior |
|---|---|---|
| Split parts add up exactly to the expense | `ShareSplitter` (largest-remainder method on integer cents) + assertion in `DuesService` before commit | Transaction rolled back; `500` logged (should never happen; covered by unit tests) |
| Dues generated only once per period | Period `Status` check + `RowVersion` + unique (`ExpenseId`, `ApartmentId`) charge index | `409 PERIOD_CLOSED` |
| No expenses added to a closed period | `ExpenseService` checks the period status | `409 PERIOD_CLOSED` |
| Payment > 0 and ≤ outstanding balance | `LedgerService` computes the balance inside a serializable transaction | `422 PAYMENT_EXCEEDS_BALANCE` |
| An entry or expense is reversed only once | Unique `ReversesEntryId` + expense `Status` check | `409 ALREADY_REVERSED` |
| Users only access their own building | EF Core global query filter on `BuildingId` from the JWT; service checks | `404 NOT_FOUND` (nothing about other buildings is revealed) |
| Residents only access their own apartment | Ownership check against the `ApartmentId` claim | `403 FORBIDDEN` |

### 4.9 Transactions & Concurrency

- **Operations requiring atomicity:**
  - Treasurer registration (user + building)
  - Dues generation (all charge entries + period closing)
  - Expense reversal (expense status + all reversal entries for its charges)
  - Accepting an invitation (user creation + marking the invitation used)
- **Race conditions:** If two requests generate dues for the same period at the same time, the `RowVersion` check and the unique charge index let only one commit; the other receives `409`. Two simultaneous payments for one apartment run in serializable transactions, so the balance check cannot be bypassed.
- **Duplicate requests:** The React app sends a new `ClientRequestId` (GUID) with each payment form submission. If the same request arrives twice (double click or retry), the unique index blocks the second insert and the API returns the original payment with `200`. Repeating dues generation or a reversal is refused with `409`.
- **Recovery:** Every multi-row operation runs in one transaction, so a failure leaves no partial data. A receipt file is saved before the expense row; if the database insert fails, the file is deleted, and any orphaned file is harmless because it is never referenced.

---

## 5. API & Interface Design

All endpoints are under `/api`, use JSON (except receipt upload and download) and require a valid JWT unless marked Public.

### 5.1 Endpoint / Operation Overview

| ID | Method | Path / operation | Required role | Purpose | PRD reference |
|---|---|---|---|---|---|
| API-01 | POST | `/api/auth/register` | Public | Create a treasurer account and the building | R1 |
| API-02 | POST | `/api/auth/login` | Public | Log in and receive a JWT | R1, R5 |
| API-03 | POST | `/api/auth/accept-invitation` | Public (valid token) | Create a resident account linked to an apartment | R1 |
| API-04 | GET / POST | `/api/apartments` | GET: Treasurer · POST: Treasurer | List or add apartments | R1 |
| API-05 | PUT | `/api/apartments/{id}` | Treasurer | Update occupant type, share units or active status | R1 |
| API-06 | POST | `/api/apartments/{id}/invitations` | Treasurer | Create an invitation link | R1 |
| API-07 | GET / POST | `/api/expenses?period=yyyy-MM` | GET: Treasurer, Resident · POST: Treasurer | List expenses or add one (multipart, with optional receipt) | R2 |
| API-08 | GET | `/api/expenses/{id}/receipt` | Treasurer, Resident (same building) | Download a receipt image | R2 |
| API-09 | POST | `/api/expenses/{id}/reverse` | Treasurer | Reverse an expense and its charges | R4 |
| API-10 | GET | `/api/periods` | Treasurer | List periods with status and totals | R3 |
| API-11 | POST | `/api/periods/{yyyy-MM}/generate-dues` | Treasurer | Split the period's expenses and close it | R3 |
| API-12 | POST | `/api/payments` | Treasurer | Record a full or partial payment | R4 |
| API-13 | POST | `/api/ledger-entries/{id}/reverse` | Treasurer | Reverse a payment | R4 |
| API-14 | GET | `/api/apartments/{id}/statement` | Treasurer (any apartment), Resident (own apartment) | Statement, month statuses and balance | R5 |
| API-15 | GET | `/api/building/summary?period=yyyy-MM` | Treasurer, Resident | Spending by category, collected amount and apartment balances (balances for treasurer only) | R5 |
| API-16 | POST | `/api/auth/check-invitation` | Public (token in the body) | Tell whether an invitation link is still valid when it is opened (`410 INVITATION_INVALID` if not) | R1 |
| API-17 | GET | `/api/auth/me` | Treasurer, Resident | The logged-in user; useful to check a token | R1, R5 |
| API-18 | GET | `/api/health` | Public | Shows that the API is running; returns no data | — |

### 5.2 Detailed Contracts

**Operation ID:** API-11
**Method / route:** `POST /api/periods/{yyyy-MM}/generate-dues`
**Purpose:** Split every active expense of the period between active apartments and close the period.
**Authentication and authorization:** Treasurer only; the building comes from the JWT.
**Request parameters / body:** Route `period` in `yyyy-MM` format. No body.
**Success response:** `200 OK` with `{ period, totalCents, charges: [{ apartmentNumber, amountCents }] }`.
**Failure responses:** `400` invalid period format · `401` not authenticated · `403` not a treasurer · `409 PERIOD_CLOSED` already generated · `422 NO_EXPENSES` no active expenses (also when the month has no expenses at all) · `422 NO_APARTMENTS` no active apartments.
**Data changes / side effects:** Inserts one `Charge` entry per (expense, apartment) and sets the period to `Closed`, in one transaction.
**Idempotency / concurrency behavior:** A second call returns `409`; concurrent calls are resolved by `RowVersion` and the unique charge index.

**Operation ID:** API-12
**Method / route:** `POST /api/payments`
**Purpose:** Record a full or partial payment for one apartment.
**Authentication and authorization:** Treasurer only; the apartment must belong to the treasurer's building.
**Request parameters / body:** `{ clientRequestId: guid (required), apartmentId: guid, amountCents: integer > 0, paidOn: date (not in the future), method: "Cash" | "BankTransfer", note?: string ≤ 200 }`
**Success response:** `201 Created` with `{ entryId, apartmentId, amountCents, newBalanceCents }`. If the same `clientRequestId` was already recorded: `200 OK` with the original result.
**Failure responses:** `400` validation error · `401` · `403` · `404` apartment not found in this building · `422 PAYMENT_EXCEEDS_BALANCE` (response includes `outstandingCents`).
**Data changes / side effects:** Inserts one `Payment` entry with a negative amount.
**Idempotency / concurrency behavior:** Unique `ClientRequestId`; serializable transaction around the balance check and insert.

**Operation ID:** API-09
**Method / route:** `POST /api/expenses/{id}/reverse`
**Purpose:** Cancel an expense entered by mistake.
**Authentication and authorization:** Treasurer only; the expense must belong to the treasurer's building.
**Request parameters / body:** `{ reason: string, 3–200 characters }`
**Success response:** `200 OK` with `{ expenseId, status: "Reversed", reversalEntries: [{ apartmentNumber, amountCents }] }`. If the period is still open, the list is empty because no charges exist yet.
**Failure responses:** `400` missing reason · `401` · `403` · `404` · `409 ALREADY_REVERSED`.
**Data changes / side effects:** Sets the expense status to `Reversed`. If charges exist, inserts one `Reversal` entry per charge with the opposite amount, in the same transaction.
**Idempotency / concurrency behavior:** The unique `ReversesEntryId` and status check make a second reversal fail with `409`.

#### Response Shapes

```json
{
  "success": true,
  "data": {
    "entryId": "6f1c2a9e-0000-4000-8000-000000000001",
    "apartmentId": "6f1c2a9e-0000-4000-8000-0000000000aa",
    "amountCents": 2000,
    "newBalanceCents": 1334
  }
}
```

```json
{
  "success": false,
  "error": {
    "code": "PAYMENT_EXCEEDS_BALANCE",
    "message": "The payment is larger than the outstanding balance of $13.34."
  }
}
```

---

## 6. Authentication, Authorization & Privacy

### 6.1 User Roles

| Role | Responsibilities | Allowed resources | Restricted actions |
|---|---|---|---|
| Guest | Register as treasurer, log in, accept an invitation | Public auth endpoints only | Everything else |
| Treasurer | Manage apartments, expenses, dues and payments for their building | All data of their own building | Any data of another building; editing or deleting ledger entries |
| Resident | View their apartment's statement and the building's spending | Own statement, building expenses and receipts, spending summary | Any create or change action; other apartments' statements; apartment balances list |

### 6.2 Permission Matrix

| Action | Guest | Treasurer | Resident |
|---|---|---|---|
| Register a building / accept an invitation | Yes | No | No |
| Add or update apartments, create invitations | No | Yes | No |
| Record or reverse expenses | No | Yes | No |
| View expenses and receipts of own building | No | Yes | Yes |
| Generate dues | No | Yes | No |
| Record or reverse payments | No | Yes | No |
| View own apartment statement | No | Yes (any apartment) | Yes (own only) |
| View another apartment's statement | No | Yes (same building) | No |
| View all apartment balances | No | Yes | No |
| Access another building's data | No | No | No |

### 6.3 Security Controls

- **Authentication:** Email and password with ASP.NET Core Identity (PBKDF2 hashing). Login returns a JWT signed with HMAC-SHA256, valid for 2 hours, containing `sub`, `role`, `buildingId` and `apartmentId`. The React app keeps the token in memory (not `localStorage`). Logout discards the token in the client; there are no refresh tokens in the MVP. Five failed logins lock the account for 5 minutes (Identity lockout).
- **Server-side authorization:** Role policies on every controller action. The building ID always comes from the token, never from the request. An EF Core global query filter on `BuildingId` is applied to every building-owned entity, and residents are checked against their `ApartmentId` claim.
- **Input validation:** Data annotations and FluentValidation-style checks on every request DTO (types, lengths, ranges, enums), plus database check constraints as a second line of defense.
- **Data protection:** Only name, email and apartment number are collected. HTTPS is enforced in all hosted environments (HSTS). CORS allows only the React app's origin.
- **Secrets management:** The JWT signing key and connection string come from environment variables or .NET User Secrets in development. They are never committed; `.gitignore` excludes settings files with secrets.
- **File uploads:** JPG or PNG only, checked by file signature (magic bytes), not just the extension; maximum 5 MB; stored with a random GUID file name outside `wwwroot`; downloaded only through API-08 after the building check, with `Content-Disposition: attachment` and `X-Content-Type-Options: nosniff`.
- **Abuse prevention:** ASP.NET Core rate limiter on auth endpoints (10 requests per minute per IP); idempotency key on payments; one-time, expiring invitation tokens stored only as hashes.
- **Retention / deletion:** Financial records are retained permanently for the building's history. When an apartment is deactivated, its residents can no longer log in (`403 APARTMENT_INACTIVE`); a login token they already have stays valid for at most 2 hours. Past entries stay attached to the apartment.

**Sensitive data collected and justification:** Name and email (needed for login and to identify the treasurer and residents). Payment amounts per apartment (the core function). No ID numbers, phone numbers or bank details.
**Primary security risk and mitigation:** A user reading or changing another building's or apartment's financial data by changing an ID in a request (IDOR). This is mitigated by taking the building from the token, applying the global `BuildingId` query filter, checking apartment ownership for residents, returning `404` for other buildings' IDs, and covering these cases with integration tests T-07 and T-11.

---

## 7. Business Rules, State Transitions & Failure Cases

### 7.1 Critical Rules

| Rule / scenario | Expected behavior | Enforcement | User-facing feedback |
|---|---|---|---|
| Dues generated twice for the same month (double click or two tabs) | Only the first succeeds | Period status + `RowVersion` + unique charge index | "Dues for this month have already been generated." |
| Payment larger than the outstanding balance | Payment rejected | Balance check in a serializable transaction | "The payment is larger than the outstanding balance of $X." |
| Invalid expense amount or receipt file | Expense not saved | Request validation + check constraints + file signature check | Field-level error messages |
| Resident accesses another apartment or a treasurer action | Request refused, no data returned | Role policy + apartment ownership check + building query filter | "You don't have access to this page." |
| Database unavailable during an operation | Nothing is partially saved | Transactions; global exception handler | "Something went wrong, please try again." (details logged on the server only) |

### 7.2 State Transitions

**Billing period**

| Current state | Allowed action | Next state | Authorized role |
|---|---|---|---|
| (none) | First expense recorded in that month | Open | Treasurer |
| Open | Generate dues | Closed | Treasurer |

**Expense**

| Current state | Allowed action | Next state | Authorized role |
|---|---|---|---|
| Active | Reverse (with reason) | Reversed | Treasurer |

**Invitation**

| Current state | Allowed action | Next state | Authorized role |
|---|---|---|---|
| Pending | Accept before expiry | Used | Guest with the token |
| Pending | 7 days pass | Expired (computed from `ExpiresAt`) | System |

**Forbidden transitions:** Closed → Open; Reversed → Active; Used or Expired → Pending; any update or deletion of a ledger entry.
**Audit trail:** Period closing (who, when), expense and payment creation (who, when), and every reversal (who, when, reason, which entry) are recorded.

---

## 8. Testing & Quality Strategy

### 8.1 Test Matrix

| Test ID | PRD ID / technical risk | Test level | Steps / sample data | Expected result |
|---|---|---|---|---|
| T-01 | R1 | Integration | Add apartments A (2 units), B (1), C (1); then add a second "A" | Percentages 50% / 25% / 25%; duplicate rejected with `409` |
| T-02 | R2 | Integration | Record a $200.00 expense with a 1 MB JPG in an open month | `201`; expense listed; receipt downloadable by a resident of the same building |
| T-03 | R3 rounding | Unit | `ShareSplitter(10000, [A:1, B:1, C:1])` and 1,000 random amounts and unit sets | `[3334, 3333, 3333]`; the sum always equals the input amount |
| T-04 | R3 | Integration | Generate dues for a period with $100.00 and $10.00 expenses | Charges A 3668, B 3666, C 3666; period `Closed` |
| T-05 | R4 | Integration | A owes 1334 (Oct) + 3334 (Nov); record a payment of 2000 | Balance 2668; October Paid, November Partially paid |
| T-06 | R5 | Integration | Resident A requests their own statement | All entries with running balance; final balance 1334 |
| T-07 | Permissions (IDOR) | Integration | Treasurer of building 1 requests an apartment of building 2 | `404`; no data returned |
| T-08 | Invalid input | Integration | Expense amount 0; a 6 MB file; a `.exe` renamed to `.jpg` | `400` for each; nothing saved |
| T-09 | Concurrency | Integration | Two parallel `generate-dues` calls for the same period | Exactly one `200`, one `409`; exactly one set of charges |
| T-10 | Duplicate / limit | Integration | Same payment sent twice with the same `clientRequestId`; then a payment above the balance | One entry recorded (second call returns the original); `422` for the excess payment |
| T-11 | Permissions | Integration | Resident A requests B's statement and calls `POST /api/payments` | `403` for both |
| T-12 | Main user journey | End-to-end | PRD Section 6 test | All final balances match exactly (see 8.3) |
| T-13 | Accuracy (PRD §2.3) | Integration | Full month for 16 apartments with different share units: 6 expenses, full and partial payments, 1 reversal | Every share and balance equals the Excel reference in `docs/verification/16-apartments.xlsx` |
| T-14 | Deactivated apartment | Integration | Deactivate an apartment with two residents, then log in as each | `403 APARTMENT_INACTIVE`; login works again after reactivation |
| T-15 | Security logging | Integration | Refused access and failed logins | Logged with user ID and path; no password, token or email in the log |

### 8.2 Minimum Test Coverage by Concern

- **Unit tests:** `ShareSplitter` (exact sums, ties, unequal units), `PaymentAllocator` (oldest month first), validation rules.
- **Integration tests:** `WebApplicationFactory` with a test SQL Server database. They cover each endpoint's success path, the database constraints, transactions and authorization rules.
- **End-to-end test:** The PRD Section 6 journey, run manually through the React app with seeded synthetic data and a written checklist.
- **Negative / failure tests:** T-07 to T-11 (unauthorized access, invalid input, concurrent dues generation, duplicate payment, excess payment).
- **Manual checks:** Screens usable on a phone-width screen (residents mainly use phones), form error messages are readable, and amounts always show two decimal places.

### 8.3 Primary MVP Acceptance Test

**Setup:** Empty database. Treasurer account; building "Test Building"; apartments A, B and C with 1 share unit each; residents A and B invited and registered.
**Steps:**
1. Record a $100.00 cleaning expense and a $10.00 repairs expense for November 2026.
2. Generate November dues.
3. Record a $20.00 cash payment for apartment A.
4. Reverse the $10.00 expense with the reason "Entered by mistake".
5. Log in as Resident A and open the statement.
6. As Resident A, try to open apartment B's statement and to record a payment.

**Expected states:** After step 2: A $36.68, B $36.66, C $36.66, period Closed. After step 3: A $16.68. After step 4: A $13.34, B $33.33, C $33.33, and the expense is shown as Reversed with its reason.
**Pass/fail rule:** Pass only if all final balances match to the cent, the active charges total exactly $100.00, a second dues generation for November is refused, and both actions in step 6 are refused with no data change.
**Recovery test:** Click "Record payment" twice quickly in step 3. Exactly one $20.00 payment must be recorded.

---

## 9. Development Workflow & Deployment

### 9.1 Repository and Collaboration

- **Repository:** One public GitHub repository, `techtalks-binaye`, with `/backend` (ASP.NET Core solution), `/frontend` (React app) and `/docs` (PRD, TDD and diagrams).
- **Branches:** Work is committed directly to `main`, one commit per Jira story with its key, for example `BIN-23: ...`. With one developer there is nobody to review pull requests, so the automated tests and CI are the check before each deployment.
- **Code standards:** `.editorconfig` and `dotnet format` for C#; ESLint for React. C# uses PascalCase for public members; API JSON uses camelCase. Public service methods have XML summary comments.
- **Issue / task tracking:** Jira board with one epic per requirement (R1–R5). Stories are small enough to finish in 1–2 days and are all assigned to Jana Alamir.

### 9.2 Environments & Configuration

| Environment | Purpose | Hosting / runtime | Data policy |
|---|---|---|---|
| Local | Developer testing | .NET SDK 8 or later (projects target `net8.0`), SQL Server LocalDB/Express, Vite dev server | Synthetic |
| Evaluation | TechTalks opens the public link on their own, possibly days after Dec 21 | Azure App Service B1 (Linux) + Azure SQL Database Free edition (32 MB), both in Austria East; receipts in `/home/data/receipts`; deployed manually from `main` with `deploy.ps1` | Synthetic: seeded demo building, treasurer and residents (accounts listed in the README) |
| Production | Not applicable for the MVP | — | — |

**Required environment variable names (no values):** `ConnectionStrings__DefaultConnection`, `Jwt__SigningKey`, `Jwt__Issuer`, `Jwt__Audience`, `Storage__ReceiptsPath`, `Cors__AllowedOrigin` (API); `VITE_API_BASE_URL` (frontend).
**Database migrations / initialization:** EF Core migrations are committed in the repository. The seed command below applies them, or `dotnet ef database update` does it without demo data.
**Seed data:** `dotnet run --project Binaye.Api -- seed` applies the migrations and creates the synthetic "Test Building" with apartments A, B and C, one treasurer and two residents, plus three demo months. It runs only on request, against the local or the live database, and running it twice changes nothing.
**Build and release:** `dotnet build` and `dotnet test` for the API; `npm ci` and `npm run build` for the frontend. A demo deployment is triggered manually from `main`.
**CI/CD checks:** GitHub Actions on every push and pull request (`.github/workflows/ci.yml`): restore, build, `dotnet format --verify-no-changes`, unit and integration tests (SQL Server service container), and frontend lint and build.
**Logging and monitoring:** ASP.NET Core built-in logging. Unhandled exceptions, failed logins and rejected authorization attempts are logged with user ID and request path, never passwords, tokens or receipt contents.
**Rollback / recovery:** Redeploy the previous successful build. Migrations are additive only during the MVP; a failed migration is fixed with a new migration, not by editing an applied one.
**Hosting limits / costs:** App Service B1 (paid from the Azure for Students credit) is kept running with Always On from the first deploy until the evaluation is finished, then scaled down. The database uses the fixed Free edition: $0, 5 DTU, 32 MB, and it never pauses. 32 MB is enough for the evaluation because receipt photos are files on the App Service disk, not database rows.

---

## 10. Technical Risks & Design Decisions

### 10.1 Risk Register

| Risk | Probability / impact | Mitigation | Fallback or contingency | Owner |
|---|---|---|---|---|
| Rounding or allocation errors produce balances that are off by a cent | Medium / High | Integer cents only; `ShareSplitter` isolated as a pure function with unit tests over many random inputs; sum assertion before commit | Block dues generation if the sum check fails, and fix before the demo | Jana |
| One building's or apartment's data leaks to another user (IDOR) | Medium / High | Building ID from the token only; global query filter; ownership checks; dedicated negative tests T-07 and T-11 | Disable affected endpoints until fixed | Jana |
| One developer cannot finish all five requirements before the deadline | Medium / Medium | Build one vertical slice first (apartments → expense → dues → statement), then payments and reversals; keep the scope frozen | Simplify the summary page (API-15) to totals only; keep R1–R5 core behavior | Jana |

### 10.2 Important Engineering Decisions

**Append-only ledger for balances**
- **Decision:** Store every charge, payment and correction as an immutable `LedgerEntry`; the balance is the sum of entries.
- **Context:** Trust and correct balances are the main value of the product; mistakes must be fixable without hiding them.
- **Alternatives considered:** A `Balance` column on each apartment updated on every change.
- **Rationale:** The ledger keeps full history, makes reversals natural and allows any balance to be verified.
- **Trade-offs:** Balances are computed with `SUM` queries, which is fast enough for under 100 apartments, and the model is slightly more complex to explain.

**Integer cents with the largest-remainder method**
- **Decision:** Store money as `bigint` cents and split with the largest-remainder method, with ties going to the lowest apartment number.
- **Context:** The PRD requires that split parts add up exactly to each expense.
- **Alternatives considered:** `decimal(18,2)` with standard rounding per apartment.
- **Rationale:** Standard rounding can lose or create a cent; integer cents with remainder distribution is exact and deterministic.
- **Trade-offs:** Amounts must be converted for display; the cent difference between apartments has to be explained to users.

**Split each expense separately, not the month's total**
- **Decision:** Create one charge per apartment per expense during dues generation.
- **Context:** Reversing a single expense after dues are generated must cancel exactly its own charges.
- **Alternatives considered:** Split the month's total once per apartment.
- **Rationale:** Per-expense charges make reversals exact and let statements show which expense each charge comes from.
- **Trade-offs:** More ledger rows (expenses × apartments per month), which is negligible at this scale.

**Credit balance after reversing an already-paid expense**
- **Decision:** If an expense whose charges were already paid is reversed, the apartment's balance is allowed to become negative and is shown as a credit (for example, "Credit $3.34"). The reversal is not blocked.
- **Context:** The PRD lists advance payments (credit balances) as out of scope, but also requires that any expense entered by mistake can be reversed (R4, BR-05). Example: apartment A pays $36.68 in full, then the $10.00 expense is reversed, so A's ledger sums to −334 cents.
- **Alternatives considered:** (1) Refuse the reversal when it would create a credit; (2) automatically create a refund entry.
- **Rationale:** Refusing the reversal would break R4 and leave a wrong charge in the ledger; refunds are a new feature. The ledger stays correct either way, because the balance is always the sum of entries.
- **Trade-offs:** A credit can only arise from a reversal, never from a payment: the payment limit (BR-06) still applies, so a payment can never exceed the outstanding balance, and an apartment with a credit cannot record a payment until new charges exceed the credit. `PaymentAllocator` applies the credit to the oldest unpaid month like a payment.

**Deployment on Azure for Students**
- **Decision:** One Azure App Service (Linux, .NET 8, B1 with Always On) hosts the API and also serves the built React app from `wwwroot`, with every non-`/api` route falling back to `index.html`. Data lives in an Azure SQL Database (Free edition, 32 MB). Receipts are stored on the App Service's persistent `/home` disk at `/home/data/receipts`, outside the public `wwwroot`. Secrets (`ConnectionStrings__DefaultConnection`, `Jwt__SigningKey`, `Frontend__BaseUrl`, `Storage__ReceiptsPath`) are App Service settings. HTTPS Only is enabled and the app honours the proxy's forwarded headers. The live database is migrated and seeded with the synthetic demo building and accounts from the developer's machine.
- **Context:** TechTalks evaluates by opening the link on their own, possibly days after the deadline; there is no presentation and nobody warms the site up. The MVP is built by one developer in three days.
- **Alternatives considered:** Azure Static Web Apps for React (a second deployment plus CORS); App Service F1 (free, but sleeps when idle and has a daily CPU quota); Azure Blob Storage for receipts (new code and a new service, excluded in §2.4).
- **Rationale:** One URL and one manual deployment; same origin means no CORS configuration; B1 + Always On keeps the API awake; the same SQL Server engine as LocalDB, so constraints, filtered indexes, rowversion and serializable transactions work unchanged; the `/home` disk survives restarts and redeployments.
- **Trade-offs:** B1 consumes student credit until it is scaled down after evaluation. The database is limited to 32 MB and 5 DTU, which is enough for the evaluation but not for production. The free serverless offer was planned first, but Azure refused it in the regions that the student subscription allows. Azure no longer lists .NET 8 for new sites, so the runtime version is set directly (`DOTNETCORE|8.0`); moving to .NET 10 is the first step after the MVP. EF Core's automatic retry-on-failure is not enabled because it conflicts with the explicit transactions used for registration, dues generation, payments and reversals.

**Share units instead of percentages**
- **Decision:** Each apartment has a whole number of share units; percentages are only displayed.
- **Context:** Equal thirds (33.33…%) cannot be stored exactly as percentages.
- **Alternatives considered:** Percentages that must add up to 100%.
- **Rationale:** Units are exact, easy to enter and avoid a "shares must total 100%" validation problem.
- **Trade-offs:** Treasurers have to think in units; the UI shows the resulting percentage next to each apartment.

### 10.3 Open Questions

| Open question | Proposed next action | Owner | Target resolution |
|---|---|---|---|
| Do buildings need different shares per expense category (for example, diesel)? | Ask in the follow-up treasurer interview; if needed, propose a post-MVP extension | Jana | Before M2 (data model sign-off) |
| ~~Where will the demo be hosted?~~ **Resolved (Dec 18):** Azure for Students, see §10.2 "Deployment on Azure for Students" | Create Azure resources Sat Dec 19 (evening); first full deploy Sun Dec 20 (evening); Mon Dec 21 only a final redeploy after fixes | Jana | Dec 21 |
| Should advance payments (credit) be supported? | Confirm with treasurers and the TechTalks mentor; out of scope until then | Jana | M4 |

---

## 11. Implementation Readiness & Milestones

| Milestone | Deliverable | Completion condition |
|---|---|---|
| M1 — Architecture baseline | Stack selection and system diagram | All major components and data flows are defined |
| M2 — Data and contracts | ERD, schema, and core API contracts | Main PRD workflow is fully supported |
| M3 — Security and quality | Roles, key edge cases, and test matrix | Critical risks have explicit controls and tests |
| M4 — Development readiness | Deployment plan and final TDD | No blocking design questions remain |

**Expected first implementation slice:** A treasurer logs in, adds three apartments, records one expense, generates dues, and a resident sees the resulting charge in their statement. This slice covers the React app, the API, the database and the share-splitting logic end to end.
**Known blockers:** None. The MVP is implemented and deployed.

---

## 12. Final Review Checklist

### Product Alignment

- [x] The TDD references the **correct, reviewed PRD version**.
- [x] Each major technical element supports an in-scope PRD requirement.
- [x] Excluded product features have not been reintroduced.

### Design Completeness

- [x] The chosen stack is documented and justified for the development track.
- [x] The **system architecture diagram** is readable and matches the described components.
- [x] The **ER diagram** includes entities, keys, relationships, and cardinalities.
- [x] Core tables / collections include fields, data types, constraints, and relationships.
- [x] Critical transactions, concurrency issues, and duplicate requests are addressed.
- [x] Main API endpoints / interface contracts specify inputs, outputs, errors, and permissions.

### Security, Testing & Operations

- [x] Authentication, authorization, and data-minimization decisions are documented.
- [x] Relevant business rules, state transitions, and failure cases are specified.
- [x] The test matrix covers the main PRD workflow and at least two negative scenarios.
- [x] Development workflow and deployment steps are practical and reproducible.
- [x] No credentials, secrets, or real sensitive records appear in this document.
- [x] Major risks, trade-offs, and unresolved decisions are visible.

### Final Status

**Status:** Final
**Version:** 1.1
**Outstanding blockers:** None

---

**Document principle:** Design the simplest system that **reliably satisfies the approved PRD**.
