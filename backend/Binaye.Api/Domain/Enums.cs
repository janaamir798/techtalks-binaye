namespace Binaye.Api.Domain;

// All enums are stored as strings in the database (e.g. "Treasurer", not 0),
// so the tables stay readable and match the check constraints in TDD §4.

public enum UserRole { Treasurer, Resident }

public enum OccupantType { Owner, Tenant }

/// <summary>Open = accepting expenses. Closed = dues generated (can never reopen).</summary>
public enum PeriodStatus { Open, Closed }

public enum ExpenseCategory { Cleaning, Elevator, WaterPump, Diesel, Repairs, Other }

/// <summary>Active expenses are charged; Reversed ones are kept for history but excluded.</summary>
public enum ExpenseStatus { Active, Reversed }

/// <summary>
/// Charge   = positive amount, money the apartment owes (created only by dues generation).
/// Payment  = negative amount, money the apartment paid.
/// Reversal = the exact opposite of an earlier entry, used to correct mistakes.
/// </summary>
public enum EntryType { Charge, Payment, Reversal }

public enum PaymentMethod { Cash, BankTransfer }
