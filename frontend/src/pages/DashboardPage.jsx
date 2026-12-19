import { Link } from 'react-router-dom'
import { Empty, Loaded } from '../components.jsx'
import { balanceText, money, monthName, thisMonth } from '../format.js'
import { useLoad } from '../hooks.js'
import { ApartmentBuilding } from '../scenes.jsx'

/** The treasurer's home: who owes what. Click an apartment for its statement and to record a payment. */
export default function DashboardPage() {
  const month = thisMonth()
  const state = useLoad(`/api/building/summary?period=${month}`)

  return (
    <Loaded state={state}>
      {(summary) => {
        const balances = summary.apartmentBalances
        const unpaid = balances.filter((a) => a.balanceCents > 0)
        const outstanding = unpaid.reduce((sum, a) => sum + a.balanceCents, 0)
        return (
          <>
            <h1>{summary.buildingName}</h1>
            <div className={balances.length > 0 ? 'overview' : ''}>
              <div className="figures">
                <div className="figure main">
                  <span>Still to collect</span>
                  <strong>{money(outstanding)}</strong>
                  <small>{unpaid.length} of {balances.length} apartments owe money</small>
                </div>
                <div className="figure"><span>Collected in {monthName(month)}</span><strong>{money(summary.collectedCents)}</strong></div>
                <div className="figure"><span>Spent in {monthName(month)}</span><strong>{money(summary.spentCents)}</strong></div>
              </div>
              {balances.length > 0 && <ApartmentBuilding apartments={balances} />}
            </div>

            <h2>Apartment balances</h2>
            {balances.length === 0 && (
              <Empty>No apartments yet. <Link to="/apartments">Add your first apartment</Link></Empty>
            )}
            <ul className="rows">
              {balances.map((a) => (
                <li key={a.apartmentId}>
                  <Link to={`/apartments/${a.apartmentId}`} className={a.balanceCents > 0 ? 'row owes' : 'row'}>
                    <span className="grow">
                      <strong>Apartment {a.apartmentNumber}</strong>
                      {!a.isActive && <span className="tag">Inactive</span>}
                    </span>
                    <span className={`tag ${a.balanceCents > 0 ? 'bad' : 'good'}`}>
                      {a.balanceCents > 0 ? 'Unpaid' : a.balanceCents < 0 ? 'Credit' : 'Settled'}
                    </span>
                    <span className="amount">{balanceText(a.balanceCents)}</span>
                  </Link>
                </li>
              ))}
            </ul>
          </>
        )
      }}
    </Loaded>
  )
}
