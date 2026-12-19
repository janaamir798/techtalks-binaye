import { Empty, Loaded, MonthPicker } from '../components.jsx'
import { CATEGORIES, money, monthName } from '../format.js'
import { useLoad, useMonth } from '../hooks.js'
import { CategoryIcon } from '../icons.jsx'

/** The building's spending by category, for the treasurer and the residents. */
export default function SpendingPage() {
  const [month, setMonth] = useMonth()
  const state = useLoad(`/api/building/summary?period=${month}`)

  return (
    <>
      <h1>Spending by category</h1>
      <MonthPicker month={month} onChange={setMonth} />
      <Loaded state={state}>
        {(summary) => (
          <>
            <div className="figures">
              <div className="figure main"><span>Spent</span><strong>{money(summary.spentCents)}</strong></div>
              <div className="figure"><span>Collected from apartments</span><strong>{money(summary.collectedCents)}</strong></div>
            </div>
            {summary.categories.length === 0 && <Empty>No expenses in {monthName(month)}.</Empty>}
            <ul className="bars">
              {summary.categories.map((c) => (
                <li key={c.category}>
                  <CategoryIcon category={c.category} />
                  <span>{CATEGORIES[c.category]}</span>
                  <strong>{money(c.amountCents)}</strong>
                  {/* The largest category comes first from the API and gets the full width. */}
                  <div className="bar-track"><div className={`bar cat-${c.category}`} style={{ width: `${(100 * c.amountCents) / summary.categories[0].amountCents}%` }} /></div>
                </li>
              ))}
            </ul>
          </>
        )}
      </Loaded>
    </>
  )
}
