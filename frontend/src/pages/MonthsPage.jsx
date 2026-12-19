import { useState } from 'react'
import { Link } from 'react-router-dom'
import api from '../api.js'
import { Empty, ErrorBox, Loaded, Modal } from '../components.jsx'
import { money, monthName } from '../format.js'
import { useLoad, useSubmit } from '../hooks.js'

export default function MonthsPage() {
  const state = useLoad('/api/periods')
  const [generating, setGenerating] = useState(null)

  return (
    <>
      <h1>Monthly dues</h1>
      <p className="muted">Generating dues splits a month's expenses between the apartments and closes the month.</p>
      <Loaded state={state}>
        {(months) => (
          <>
            {months.length === 0 && (
              <Empty>No months yet. A month appears here with its first expense. <Link to="/expenses">Add an expense</Link></Empty>
            )}
            <ul className="rows months">
              {months.map((m) => (
                <li key={m.period} className={m.status === 'Open' ? 'row open' : 'row'}>
                  <span className="grow">
                    <strong><Link to={`/expenses?month=${m.period}`}>{monthName(m.period)}</Link></strong>
                    <small className="muted">
                      {m.status === 'Closed'
                        ? `Dues generated on ${new Date(m.closedAt).toLocaleDateString('en-US', { dateStyle: 'medium' })}`
                        : 'Open for expenses'}
                    </small>
                  </span>
                  <span className={m.status === 'Open' ? 'tag good' : 'tag'}>{m.status}</span>
                  <span className="amount">{money(m.totalCents)}</span>
                  <span className="row-actions">
                    <button className={m.status === 'Open' ? '' : 'plain'} onClick={() => setGenerating(m)}>Generate dues</button>
                  </span>
                </li>
              ))}
            </ul>
          </>
        )}
      </Loaded>
      {generating && <GenerateDialog month={generating} onChanged={state.reload} onClose={() => setGenerating(null)} />}
    </>
  )
}

/** Asks for confirmation, then shows the result. The refusal for a closed month comes from the API. */
function GenerateDialog({ month, onChanged, onClose }) {
  const [result, setResult] = useState(null)
  const { submit, busy, error } = useSubmit(async () => {
    setResult(await api.post(`/api/periods/${month.period}/generate-dues`))
    onChanged()
  })
  const name = monthName(month.period)

  if (result) {
    return (
      <Modal title={`${name} dues generated`} onClose={onClose}>
        <table>
          <thead><tr><th>Apartment</th><th className="num">Charged</th></tr></thead>
          <tbody>
            {result.charges.map((c) => (
              <tr key={c.apartmentNumber}><td>{c.apartmentNumber}</td><td className="num">{money(c.amountCents)}</td></tr>
            ))}
          </tbody>
          <tfoot><tr><th>Total</th><td className="num">{money(result.totalCents)}</td></tr></tfoot>
        </table>
        <div className="actions"><button onClick={onClose}>Done</button></div>
      </Modal>
    )
  }

  return (
    <Modal title={`Generate ${name} dues?`} onClose={onClose}>
      <p>
        The month's {money(month.totalCents)} will be split between the active apartments by their shares.
        The month then closes: no more expenses can be added, and this can't be undone.
      </p>
      <ErrorBox error={error} />
      <div className="actions">
        <button className="plain" onClick={onClose}>Cancel</button>
        <button disabled={busy} onClick={submit}>{busy ? 'Generating…' : 'Generate dues'}</button>
      </div>
    </Modal>
  )
}
