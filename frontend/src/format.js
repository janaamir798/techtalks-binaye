// Money travels as whole cents everywhere; these helpers only change how it is shown or typed.

const dollars = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' })

/** 1334 → "$13.34", -334 → "-$3.34" (always two decimals) */
export const money = (cents) => dollars.format(cents / 100)

/** A balance in words: "$13.34", "Credit $3.34" or "$0.00" */
export const balanceText = (cents) => (cents < 0 ? `Credit ${money(-cents)}` : money(cents))

/** "20.5" → 2050, or null if it is not a valid amount. Works on the text, so nothing gets rounded. */
export function toCents(text) {
  const match = /^(\d{1,9})(?:\.(\d{1,2}))?$/.exec(text.trim())
  if (!match) return null
  return Number(match[1]) * 100 + Number((match[2] ?? '').padEnd(2, '0'))
}

/** Today's date in Lebanon as "2026-12-19", the same rule as the API. */
export const today = () => new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Beirut' }).format(new Date())
export const thisMonth = () => today().slice(0, 7)

/** "2026-11" → "November 2026" */
export const monthName = (period) =>
  new Date(`${period}-01T00:00:00Z`).toLocaleDateString('en-US', { month: 'long', year: 'numeric', timeZone: 'UTC' })

/** "2026-11-05" → "Nov 5, 2026" */
export const dateText = (date) =>
  new Date(`${date}T00:00:00Z`).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' })

/** addMonths("2026-12", 1) → "2027-01" */
export function addMonths(period, count) {
  const [year, month] = period.split('-').map(Number)
  return new Date(Date.UTC(year, month - 1 + count, 1)).toISOString().slice(0, 7)
}

export const CATEGORIES = {
  Cleaning: 'Cleaning',
  Elevator: 'Elevator',
  WaterPump: 'Water pump',
  Diesel: 'Diesel / generator',
  Repairs: 'Repairs',
  Other: 'Other',
}

export const METHODS = { Cash: 'Cash', BankTransfer: 'Bank transfer' }

export const MONTH_STATUS = {
  Paid: 'Paid',
  PartiallyPaid: 'Partially paid',
  Unpaid: 'Unpaid',
  NothingDue: 'Nothing due',
}
