import { useState } from 'react'
import api from '../api.js'
import { useAuth } from '../auth.jsx'
import { Empty, ErrorBox, Field, Loaded, Modal, MonthPicker, ReceiptDialog, ReverseDialog } from '../components.jsx'
import { CATEGORIES, dateText, money, monthName, thisMonth, today } from '../format.js'
import { useLoad, useMonth, useSubmit } from '../hooks.js'
import { CategoryIcon, Icon } from '../icons.jsx'

export default function ExpensesPage() {
  const { isTreasurer } = useAuth()
  const [month, setMonth] = useMonth()
  const state = useLoad(`/api/expenses?period=${month}`)
  const [adding, setAdding] = useState(false)
  const [reversing, setReversing] = useState(null)
  const [receipt, setReceipt] = useState(null)
  const closed = state.data?.periodStatus === 'Closed'

  function saved(savedMonth) {
    setAdding(false)
    if (savedMonth === month) state.reload()
    else setMonth(savedMonth) // the date belonged to another month: show that one
  }

  return (
    <>
      <div className="page-head">
        <h1>Expenses</h1>
        {isTreasurer && <button disabled={!state.data || closed} onClick={() => setAdding(true)}><Icon name="add" />Add expense</button>}
      </div>
      <MonthPicker month={month} onChange={setMonth} />
      <Loaded state={state}>
        {(list) => (
          <>
            <div className="total">
              <span>Total <span className={closed ? 'tag' : 'tag good'}>{list.periodStatus}</span></span>
              <strong>{money(list.totalCents)}</strong>
            </div>
            {isTreasurer && closed && <p className="muted">This month is closed because its dues have been generated.</p>}
            {list.expenses.length === 0 && <Empty>No expenses in {monthName(month)}.</Empty>}
            <ul className="rows">
              {list.expenses.map((x) => (
                <li key={x.id} className={x.status === 'Reversed' ? 'row reversed' : 'row'}>
                  <CategoryIcon category={x.category} />
                  <span className="grow">
                    <strong>{x.vendor}</strong>
                    <small className="muted">{CATEGORIES[x.category]}, {dateText(x.expenseDate)}</small>
                    {x.description && <small>{x.description}</small>}
                    {x.status === 'Reversed' && <small className="error-text">Reversed: {x.reversalReason}</small>}
                  </span>
                  <span className="amount">{money(x.amountCents)}</span>
                  <span className="row-actions">
                    {x.hasReceipt && <button className="plain" onClick={() => setReceipt(x)}><Icon name="receipt" />Receipt</button>}
                    {isTreasurer && x.status === 'Active' && <button className="plain" onClick={() => setReversing(x)}><Icon name="reverse" />Reverse</button>}
                  </span>
                </li>
              ))}
            </ul>
          </>
        )}
      </Loaded>
      {adding && <ExpenseDialog month={month} onClose={() => setAdding(false)} onSaved={saved} />}
      {reversing && (
        <ReverseDialog title="Reverse expense" url={`/api/expenses/${reversing.id}/reverse`}
          explanation={`${reversing.vendor}, ${money(reversing.amountCents)}. It stays in the list, marked as reversed${closed ? ', and its charges are cancelled for every apartment' : ''}. This can't be undone.`}
          onClose={() => setReversing(null)}
          onDone={() => { setReversing(null); state.reload() }} />
      )}
      {receipt && <ReceiptDialog expense={receipt} onClose={() => setReceipt(null)} />}
    </>
  )
}

function ExpenseDialog({ month, onSaved, onClose }) {
  const [form, setForm] = useState({
    category: 'Cleaning',
    vendor: '',
    description: '',
    amount: '',
    expenseDate: month === thisMonth() ? today() : `${month}-01`,
  })
  const [receipt, setReceipt] = useState(null)
  const { submit, busy, error, fields } = useSubmit(async () => {
    // FormData = the format browsers use to send a file together with normal fields.
    const body = new FormData()
    for (const [name, value] of Object.entries(form)) body.append(name, value)
    if (receipt) body.append('receipt', receipt)
    await api.post('/api/expenses', body)
    onSaved(form.expenseDate.slice(0, 7))
  })
  const bind = (name) => ({
    value: form[name],
    error: fields[name],
    onChange: (e) => setForm({ ...form, [name]: e.target.value }),
  })

  return (
    <Modal title="Add expense" onClose={onClose}>
      <form onSubmit={submit} noValidate>
        <Field label="Amount in US dollars" inputMode="decimal" placeholder="200.00" {...bind('amount')} />
        <Field label="Category" error={fields.category}>
          {(props) => (
            <select {...props} value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })}>
              {Object.entries(CATEGORIES).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          )}
        </Field>
        <Field label="Vendor" placeholder="Who was paid" maxLength={100} {...bind('vendor')} />
        <Field label="Date" type="date" max={today()} hint="The date decides which month the expense belongs to." {...bind('expenseDate')} />
        <Field label="Description (optional)" maxLength={250} {...bind('description')} />
        <Field label="Receipt photo (optional)" type="file" accept="image/jpeg,image/png" hint="JPG or PNG, up to 5 MB."
          error={fields.receipt} onChange={(e) => setReceipt(e.target.files[0] ?? null)} />
        <ErrorBox error={error} shownFields={['amount', 'category', 'vendor', 'expenseDate', 'description', 'receipt']} />
        <div className="actions">
          <button type="button" className="plain" onClick={onClose}>Cancel</button>
          <button disabled={busy}>{busy ? 'Saving…' : 'Save expense'}</button>
        </div>
      </form>
    </Modal>
  )
}
