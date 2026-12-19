# Product Requirements Document (PRD) — Binaye

**TechTalks | Software Engineering Internship — November 2026**
**Document type:** PRD · **Status:** Final · **Version:** 1.1

> **Purpose**
> Define **what** the Binaye MVP must deliver, **who** it serves, and **how its success will be verified**. Technical implementation is described separately in the Technical Design Document (TDD).

---

## Document Control

| Field | Response |
|---|---|
| Project name | Binaye |
| Development track | ASP.NET |
| Author and developer | Jana Alamir |
| Team history | The approved proposal names a 2-person team (Jana Alamir and Hanin Tarhini). The team changed after approval, and Jana Alamir completed the project solo. The product scope did not change. |
| PRD version | 1.1 (solo project; the requirements are the same as in 1.0) |
| Last updated | 2026-12-19 |
| Discovery & Validation document | The findings used for this PRD are in section 1.3 |
| Review status | Final |

> **Executive summary:** In Lebanese apartment buildings, monthly contributions for shared expenses are tracked informally through WhatsApp messages, notebooks and cash payments without receipts, which leads to frequent disputes about who owes what. Binaye lets the building treasurer record expenses, split them fairly between apartments by share, and record full or partial payments. Every resident can then see exactly what they owe and why.

---

## 1. Problem & Target Users

### 1.1 Problem Statement

Every month, the volunteer treasurer of a Lebanese apartment building has to collect money from each apartment for shared expenses such as cleaning, elevator maintenance, the water pump, diesel and repairs. Today the amount is announced in a WhatsApp group, payments are made in cash without a receipt, and records are kept in a notebook or Excel sheet that only the treasurer controls. When residents question an amount or a payment, there is no clear, shared record to settle it, so disputes are frequent and trust between neighbours suffers.

### 1.2 Primary User

- **Primary user / role:** The building treasurer, a resident or committee member who volunteers to collect and manage the building's monthly contributions.
- **Relevant context:** At the end of each month, when expenses must be divided between apartments, and whenever a resident pays or questions an amount.
- **Primary need:** To divide expenses correctly and keep a trustworthy record of who has paid what, without manual calculations and endless WhatsApp arguments.

**Secondary users:** Residents (apartment owners or tenants). They need to view their own balance and statement to understand what they owe and why. They do not enter financial data.

### 1.3 Evidence From Discovery

| Finding | Evidence or source | Implication for the MVP |
|---|---|---|
| The monthly amount is announced only as a message in the building's WhatsApp group, and disagreements about amounts are frequent. | Interview with a resident (real interview) | Each resident gets a personal statement that shows how each charge was calculated (R5). |
| Payments are made in cash and no receipt is given, so there is no proof of payment. | Interview with a resident (real interview) | Every payment is recorded and immediately visible to the paying resident (R4, R5). |
| Existing tools do not fit: BuildingLink and Buildium target professional property managers and are too complex and expensive for a volunteer committee, and Splitwise has no concept of apartments, shares or monthly dues. | Competitor comparison | Binaye focuses on one building, share-based splitting and a simple resident view, and leaves out portfolio and accounting features. |

**Unvalidated assumptions** (from assumed interviews, not yet confirmed with real treasurers):
- Treasurers often lose track of partial payments from previous months.
- Costs are not always split equally; some buildings use different shares per apartment.
- Residents want to see receipts for building expenses.

---

## 2. MVP Goal & Product Outcome

### 2.1 One-Sentence Goal

> The MVP enables **a building treasurer** to **split monthly expenses fairly between apartments and keep an exact, shared record of every payment** without **manual calculations, missing receipts and disputes in the WhatsApp group**.

### 2.2 Expected User Outcome

At the end of a month, the treasurer has recorded every expense with its receipt and generated each apartment's dues with one action. The treasurer has also recorded the payments received, including partial ones. Each resident can log in and see exactly how much they owe, which expenses it comes from and which payments were counted. Any mistake is corrected with a visible correction entry instead of being silently changed.

### 2.3 Success Indicator

| Metric / indicator | How it will be measured | Target or pass condition |
|---|---|---|
| Accuracy of apartment balances after a full monthly cycle | Run the end-to-end acceptance test in Section 6, and compare a 16-apartment monthly cycle with a manually calculated reference spreadsheet | 100% of apartment balances match the expected values to the cent, and the sum of all apartment charges equals the total of active expenses exactly |
| Resident understanding | During the acceptance test, a test resident uses only their statement page to answer "How much do I owe and why?" | The resident states the correct amount and names the expenses and payments behind it |

*These indicators agree with the end-to-end acceptance test in Section 6.*

---

## 3. Core User Journey

**Scenario:** At the end of November, the treasurer of a small building needs to charge each apartment its share of the month's expenses and record the payments collected.

1. **Starting point:** The building and its apartments, each with its cost share, are already registered. The treasurer has the receipts for November's expenses.
2. **First action:** The treasurer logs in and records each expense: date, category, vendor, amount and a photo of the receipt.
3. **System response:** The system validates each expense and shows the running list and total of November's expenses.
4. **Core action:** The treasurer reviews the list and confirms **Generate November dues**.
5. **System outcome:** The system splits each expense between apartments according to their shares, rounded to the cent so the parts always add up to the exact expense total. It then closes November so it cannot be charged twice and shows the amount charged to each apartment. Over the following days, the treasurer records each payment received, full or partial.
6. **Completion:** Each resident logs in and sees their personal statement: November charges per expense, payments received, and the exact remaining balance. The treasurer sees the balance of every apartment and the list of unpaid amounts.

### Alternative & Failure Paths

| Situation | Expected product behavior |
|---|---|
| Expense with a missing or invalid amount (zero, negative, or more than two decimal places) | A clear error message is shown and the expense is not saved. |
| Receipt file that is not an image or is larger than the allowed size | The upload is rejected with a message stating the allowed formats and size, and the expense is not saved until the file is fixed or removed. |
| Generating dues for a month that is already closed (including a double click) | The action is refused with the message "Dues for this month have already been generated." Apartments are never charged twice. |
| Payment larger than the apartment's outstanding balance | The payment is rejected with a message showing the current outstanding balance. |
| An expense or payment was entered by mistake | The treasurer reverses it with a required reason. The original stays visible, marked as reversed, and the correction appears in the affected statements. |
| A resident tries to view another apartment's statement, or to add or change financial data | Access is denied and no information about the other apartment is shown. |

---

## 4. Functional Requirements

### R1 — Building, Apartments & Cost Shares

- **Priority:** Must-have
- **User story:** As a **treasurer**, I want to **register my building's apartments with their cost shares and invite their residents**, so that **expenses can be split correctly and each resident can see their own statement**.
- **Expected behavior:** The treasurer registers a building and adds apartments, each with a number unique within the building, an occupant type (owner or tenant) and a cost share expressed as a whole number of share units (for example, 2 units for a large apartment and 1 unit for a small one). The product shows each apartment's resulting percentage. The treasurer can generate a single-use invitation link for an apartment, and the resident who opens it creates an account linked to that apartment only.
- **Acceptance criteria:**
  - **Given** a new building, **when** the treasurer adds apartments A (2 units), B (1 unit) and C (1 unit), **then** the apartment list shows A = 50%, B = 25% and C = 25%.
  - **Given** an apartment numbered "A" already exists in the building, **when** the treasurer adds another apartment "A", **then** the action is rejected with a duplicate-number message.
  - **Given** an invitation link that has already been used or is more than 7 days old, **when** someone opens it, **then** no account is created and the message "This invitation is no longer valid" is shown.

### R2 — Expense Entry With Receipt Photos

- **Priority:** Must-have
- **User story:** As a **treasurer**, I want to **record each building expense with its receipt photo**, so that **residents can see how their money was spent, with proof**.
- **Expected behavior:** The treasurer records an expense with a date, a category (cleaning, elevator, water pump, diesel/generator, repairs or other), a vendor name, a description, an amount in US dollars and an optional receipt photo (JPG or PNG, up to 5 MB). Expenses can only be added to a month whose dues have not been generated yet. All residents of the building can view the expense list and receipts.
- **Acceptance criteria:**
  - **Given** November is open, **when** the treasurer records a $200.00 elevator maintenance expense with a receipt photo, **then** it appears in November's expense list with its receipt, and November's total increases by $200.00.
  - **Given** any month, **when** the treasurer enters an amount of $0, a negative amount or an amount with more than two decimal places, **then** the expense is rejected with a validation message.
  - **Given** November's dues have been generated, **when** the treasurer tries to add an expense dated in November, **then** it is rejected with a message saying the month is closed.

### R3 — Monthly Dues Generation Split by Share

- **Priority:** Must-have
- **User story:** As a **treasurer**, I want to **generate each apartment's dues for the month with one action**, so that **I don't have to calculate shares by hand and every resident is charged fairly**.
- **Expected behavior:** When the treasurer generates dues for an open month, every active expense of that month is split between all apartments in proportion to their share units. Amounts are calculated in cents. Each apartment first gets its share rounded down, then any remaining cents go one at a time to the apartments with the largest rounding remainders. Ties go to the apartment that comes first in apartment-number order. The parts of every expense therefore always add up exactly to the expense amount. The month is then closed and cannot be generated again.
- **Acceptance criteria:**
  - **Given** apartments A, B and C with 1 share unit each and one $100.00 expense, **when** dues are generated, **then** A is charged $33.34, B $33.33 and C $33.33, for a total of exactly $100.00.
  - **Given** dues for November have already been generated, **when** the treasurer tries to generate them again, **then** the action is refused and no apartment receives a second charge.
  - **Given** a month with no active expenses, **when** the treasurer tries to generate dues, **then** the action is refused with the message "There are no expenses to charge for this month."

### R4 — Payments, Partial Payments & Reversal-Based Corrections

- **Priority:** Must-have
- **User story:** As a **treasurer**, I want to **record full or partial payments and correct mistakes without erasing history**, so that **every apartment's balance is always exact and trustworthy**.
- **Expected behavior:** The treasurer records a payment for an apartment with an amount, a date and a method (cash or bank transfer). A payment can be smaller than the amount owed (a partial payment), but it cannot be larger than the apartment's outstanding balance. Payments are applied to the oldest unpaid month first. Recorded expenses and payments are never edited or deleted. To fix a mistake, the treasurer reverses the entry with a required reason. The product then adds an opposite correction entry, so the original, the correction and the reason all stay visible.
- **Acceptance criteria:**
  - **Given** apartment A owes $33.34, **when** the treasurer records a $20.00 payment, **then** A's balance becomes exactly $13.34 and November is shown as partially paid.
  - **Given** A owes $13.34 for October and $33.34 for November, **when** a $20.00 payment is recorded, **then** October is shown as fully paid and $6.66 is applied to November, leaving $26.68 owed.
  - **Given** a $10.00 expense entered by mistake whose dues were already charged, **when** the treasurer reverses it with the reason "Duplicate entry", **then** each apartment's charge for that expense is cancelled by an equal correction entry, and the balances return to what they were before the expense was charged.
  - **Given** an entry that has already been reversed, **when** the treasurer tries to reverse it again, **then** the action is refused.

### R5 — Resident Balances & Personal Statement

- **Priority:** Must-have
- **User story:** As a **resident**, I want to **see my apartment's balance and a statement of every charge and payment**, so that **I know exactly how much I owe and why**.
- **Expected behavior:** A resident sees their apartment's current balance and a dated statement listing every charge (with the expense it comes from), every payment and every correction, with a running balance and the payment status of each month. The resident also sees the building's spending by category for each month. The treasurer sees the same statement for any apartment and a list of every apartment's balance.
- **Acceptance criteria:**
  - **Given** apartment A was charged $33.34 and paid $20.00, **when** A's resident opens their statement, **then** it shows the $33.34 charge linked to its expense, the $20.00 payment and a balance of $13.34.
  - **Given** a logged-in resident of apartment A, **when** they try to open apartment B's statement, **then** access is denied and none of B's information is shown.

---

## 5. MVP Scope, Boundaries & Product Rules

### 5.1 In Scope

- Registering one building, its apartments, their cost shares and resident invitations
- Recording expenses with categories, vendors and receipt photos
- Generating monthly dues split by share, rounded exactly to the cent
- Recording full and partial payments, applied to the oldest unpaid month first
- Correcting expenses and payments through visible reversal entries
- Resident statements, apartment balances and monthly spending by category

### 5.2 Explicitly Out of Scope

- Committee proposals and voting
- Online payment and payment-provider integration
- Payments made in advance (credit balances)
- Currencies other than US dollars (no LBP and no exchange rates)
- Arabic right-to-left interface
- Email, SMS or WhatsApp reminders
- Managing several buildings or a property-manager portfolio dashboard
- Changing an apartment's share after dues have been generated for it (shares apply to future months only)

### 5.3 Product Rules & Constraints

| Rule ID | Product rule | Reason |
|---|---|---|
| BR-01 | Only the treasurer can add or change apartments, expenses, dues and payments. Residents have read-only access. | Financial records must have one accountable editor. |
| BR-02 | A resident can only see their own apartment's statement, plus building-wide expense totals and receipts. Data from one building is never visible to another building. | Each household's payment history is private. |
| BR-03 | The parts of every split expense must add up exactly to the expense amount, to the cent. | Missing or extra cents are a source of disputes. |
| BR-04 | Dues can be generated only once per month. After generation, the month is closed to new expenses. | Prevents double charging. |
| BR-05 | Expenses and payments are never edited or deleted. Mistakes are fixed only by a reversal entry with a reason, and an entry can be reversed only once. | Keeps a complete, trustworthy history. |
| BR-06 | A payment must be greater than $0 and no larger than the apartment's outstanding balance, and it is applied to the oldest unpaid month first. | Keeps balances exact and shows clearly which month is unpaid. |

---

## 6. End-to-End MVP Acceptance Test

| Item | Required description |
|---|---|
| Test name | Monthly cycle with rounding, partial payment and correction |
| Related requirements | R1, R2, R3, R4, R5 |
| Test users / roles | 1 treasurer; 2 residents (Resident A linked to apartment A, Resident B linked to apartment B) |
| Test data / initial state | Empty system. Building "Test Building", apartments A, B and C with 1 share unit each. Month: November 2026. |
| Test actions | (1) Treasurer adds the 3 apartments and invites Residents A and B. (2) Treasurer records a $100.00 cleaning expense and a $10.00 repairs expense for November. (3) Treasurer generates November dues. (4) Treasurer records a $20.00 cash payment for apartment A. (5) Treasurer reverses the $10.00 expense with the reason "Entered by mistake". (6) Resident A opens their statement. (7) Resident A tries to open apartment B's statement. |
| Expected results | After step 3: A = $36.68 ($33.34 + $3.34), B = $36.66, C = $36.66 (total $110.00). After step 4: A = $16.68. After step 5: A = $13.34, B = $33.33, C = $33.33. At step 6, Resident A sees both charges, the $20.00 payment, the $3.34 correction and a balance of $13.34. At step 7, access is denied. |
| Measurable pass condition | All 3 final balances match exactly; the sum of active charges equals $100.00; a second "Generate November dues" is refused; step 7 is denied. |
| Failure / abuse test | Resident A tries to record a payment or open apartment B's statement: both are refused and no data changes. |

### Test Procedure

1. Log in as the treasurer, create the building and apartments A, B and C (1 unit each), and invite Residents A and B.
2. Record the $100.00 and $10.00 November expenses and generate November dues. Check that the charges are $36.68, $36.66 and $36.66 (total $110.00).
3. Record a $20.00 payment for apartment A. Check that A's balance is $16.68. Click "Generate November dues" again and check that it is refused.
4. Reverse the $10.00 expense with a reason. Check that the balances are A = $13.34, B = $33.33 and C = $33.33. Log in as Resident A and check that the statement shows the correct entries and a balance of $13.34.
5. As Resident A, try to open apartment B's statement and to record a payment. Check that both are refused.

**Pass condition:** Every balance listed above matches to the cent, no month is charged twice, the reversed expense stays visible with its reason, and every unauthorized action is refused with no data change.

---

## 7. Open Questions & Assumptions

| Open question / assumption | Why it matters | How it will be resolved |
|---|---|---|
| How do real treasurers decide each apartment's share (equal, by apartment size, by floor, or different per expense type)? | If shares differ per expense type (for example, diesel), a single share per apartment may not be enough. | Interview at least one real building treasurer before finalizing R1 and R3. |
| How often do residents pay partially or in advance? | Advance payments are out of scope. If they are common, residents with credit may need support. | Ask treasurers in the follow-up interview; review with the TechTalks mentor. |
| Will treasurers record payments in the app instead of their notebook or Excel? | Adoption depends on recording a payment being faster than the current method. | Show the payment-recording flow to a treasurer during the follow-up interview. |

---

## 8. Readiness Checklist

- [x] The problem statement and primary user are supported by discovery evidence.
- [x] The MVP has **one clearly defined end-to-end journey**.
- [x] There are **three to five essential requirements**, each with a clear priority.
- [x] Every must-have requirement has **testable acceptance criteria**.
- [x] The **in-scope** and **out-of-scope** lists are explicit and consistent.
- [x] Important product rules, privacy expectations, and failure cases are documented.
- [x] The main MVP acceptance test is **repeatable and measurable**.
- [x] Unvalidated assumptions and open questions are identified.
- [x] The PRD does not contain architecture, ER diagrams, database schemas, or API design.
- [x] The author has reviewed the final version of this document.
- [x] Coding did **not start** before the required review and authorization.

---

*Software Engineering Internship · November 2026*
