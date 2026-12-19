import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import api from '../api.js'
import { useAuth } from '../auth.jsx'
import { Empty, ErrorBox, Field, Loaded, Modal, ReceiptDialog, ReverseDialog } from '../components.jsx'
import { balanceText, CATEGORIES, dateText, METHODS, money, MONTH_STATUS, monthName, toCents, today } from '../format.js'
import { useLoad, useSubmit } from '../hooks.js'
import { CategoryIcon, Icon } from '../icons.jsx'

const STATUS_COLOR = { Paid: 'good', PartiallyPaid: 'warn', Unpaid: 'bad', NothingDue: '' }

/** An apartment's statement. Residents see their own as their home page; the treasurer can open any. */
export default function StatementPage() {
  const { user, isTreasurer } = useAuth()
  const { id } = useParams()
  const state = useLoad(`/api/apartments/${id ?? user.apartmentId}/statement`)
  const [paying, setPaying] = useState(false)
  const [reversing, setReversing] = useState(null)
  const [receipt, setReceipt] = useState(null)

  function closeAndReload() {
    setPaying(false)
    setReversing(null)
    state.reload()
  }

  return (
    <>
      {isTreasurer && <p><Link to="/">‹ All balances</Link></p>}
      <Loaded state={state}>
        {(s) => (
          <>
            <h1>Apartment {s.apartmentNumber}</h1>
            <div className="statement-page">
              <div>
                <div className={`figure bill ${s.balanceCents > 0 ? 'dark' : 'lit'}`}>
                  <span className="bill-window" aria-hidden="true" />
                  <span>{s.balanceCents > 0 ? (isTreasurer ? 'Owes' : 'You owe') : 'Balance'}</span>
                  <strong>{balanceText(s.balanceCents)}</strong>
                  {isTreasurer && (
                    <button disabled={s.outstandingCents === 0} onClick={() => setPaying(true)}>Record payment</button>
                  )}
                </div>

                <h2>Months</h2>
                {s.months.length === 0 && <Empty>No dues have been charged yet.</Empty>}
                <ul className="rows">
                  {[...s.months].reverse().map((m) => (
                    <li key={m.period} className="row">
                      <span className="grow">
                        <strong>{monthName(m.period)}</strong>
                        <small className="muted">{money(m.paidCents)} paid of {money(m.chargedCents)}</small>
                        {m.chargedCents > 0 && <span className="paid-track" aria-hidden="true"><i style={{ width: `${(100 * m.paidCents) / m.chargedCents}%` }} /></span>}
                      </span>
                      <span className={`tag ${STATUS_COLOR[m.status]}`}>{MONTH_STATUS[m.status]}</span>
                      <span className="amount">{money(m.remainingCents)}</span>
                    </li>
                  ))}
                </ul>

              </div>
              <div>
                {s.entries.length > 0 && <h2>Statement</h2>}
                <ul className="rows statement timeline">
                  {s.entries.map((e) => (
                    <li key={e.id} className={e.isReversed ? 'row reversed' : 'row'}>
                      <EntryIcon entry={e} />
                      <span className="grow">
                        <strong>{titleOf(e)}</strong>
                        <small className="muted">{dateText(e.date)}{e.period && `, ${monthName(e.period)} dues`}</small>
                        {detailOf(e) && <small>{detailOf(e)}</small>}
                        {e.isReversed && <small className="error-text">Reversed, see the correction below</small>}
                        <span className="entry-actions">
                          {e.type === 'Charge' && e.expense.hasReceipt && (
                            <button className="link" onClick={() => setReceipt(e.expense)}>Receipt</button>
                          )}
                          {isTreasurer && e.type === 'Payment' && !e.isReversed && (
                            <button className="link" onClick={() => setReversing(e)}>Reverse payment</button>
                          )}
                        </span>
                      </span>
                      <span className="amount">
                        <span className={e.amountCents < 0 ? 'minus' : ''}>{e.amountCents > 0 && '+'}{money(e.amountCents)}</span>
                        <small className="muted">Balance {balanceText(e.runningBalanceCents)}</small>
                      </span>
                    </li>
                  ))}
                </ul>
              </div>
            </div>

            {paying && <PaymentDialog statement={s} onClose={() => setPaying(false)} onSaved={closeAndReload} />}
          </>
        )}
      </Loaded>
      {reversing && (
        <ReverseDialog title="Reverse payment" url={`/api/ledger-entries/${reversing.id}/reverse`}
          explanation={`The ${money(-reversing.amountCents)} payment of ${dateText(reversing.date)} stays visible, and a correction adds the amount back to what is owed. This can't be undone.`}
          onClose={() => setReversing(null)} onDone={closeAndReload} />
      )}
      {receipt && <ReceiptDialog expense={receipt} onClose={() => setReceipt(null)} />}
    </>
  )
}

/** The dot on the timeline: the expense category for a charge, otherwise a payment or a correction. */
function EntryIcon({ entry }) {
  if (entry.type === 'Charge') return <CategoryIcon category={entry.expense.category} />
  const isPayment = entry.type === 'Payment'
  return <span className={`cat ${isPayment ? 'entry-payment' : 'entry-correction'}`}><Icon name={isPayment ? 'payment' : 'reverse'} /></span>
}

function titleOf({ type, expense, paymentMethod }) {
  if (type === 'Payment') return `Payment, ${METHODS[paymentMethod].toLowerCase()}`
  const name = expense && `${CATEGORIES[expense.category]}, ${expense.vendor}`
  if (type === 'Charge') return name
  return expense ? `Correction of ${name}` : 'Correction of a payment'
}

function detailOf({ type, expense, description }) {
  if (type === 'Charge') return `Share of ${money(expense.amountCents)}`
  if (type === 'Reversal') return `Reason: ${description}`
  return description === 'Payment received' ? '' : description // only show a note the treasurer typed
}

function PaymentDialog({ statement, onSaved, onClose }) {
  // One ID for this opened form. If the same form reaches the API twice (double click, or a retry
  // after a lost connection), the API recognises the ID and records the payment only once.
  const [clientRequestId] = useState(() => crypto.randomUUID())
  const [form, setForm] = useState({ amount: '', paidOn: today(), method: 'Cash', note: '' })
  const { submit, busy, error, fields } = useSubmit(async () => {
    const amountCents = toCents(form.amount)
    if (!amountCents) {
      const message = 'Enter an amount greater than $0 with at most 2 decimals, for example 20.00.'
      throw { message, fields: { amountCents: message } }
    }
    await api.post('/api/payments', {
      clientRequestId,
      apartmentId: statement.apartmentId,
      amountCents,
      paidOn: form.paidOn || null,
      method: form.method,
      note: form.note,
    })
    onSaved()
  })
  const set = (name) => (e) => setForm({ ...form, [name]: e.target.value })

  return (
    <Modal title={`Record payment, apartment ${statement.apartmentNumber}`} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        <p>
          Outstanding balance: <strong>{money(statement.outstandingCents)}</strong>. A smaller payment is fine;
          the oldest month is paid first.
        </p>
        <Field label="Amount in US dollars" inputMode="decimal" placeholder="20.00" value={form.amount}
          onChange={set('amount')} error={fields.amountCents} />
        <Field label="Date" type="date" max={today()} value={form.paidOn} onChange={set('paidOn')} error={fields.paidOn} />
        <Field label="Method">
          {(props) => (
            <select {...props} value={form.method} onChange={set('method')}>
              {Object.entries(METHODS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          )}
        </Field>
        <Field label="Note (optional)" maxLength={200} value={form.note} onChange={set('note')} error={fields.note} />
        <ErrorBox error={error} shownFields={['amountCents', 'paidOn', 'note']} />
        <div className="actions">
          <button type="button" className="plain" onClick={onClose}>Cancel</button>
          <button disabled={busy}>{busy ? 'Saving…' : 'Record payment'}</button>
        </div>
      </form>
    </Modal>
  )
}
