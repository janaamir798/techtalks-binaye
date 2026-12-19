import { useEffect, useId, useRef, useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import api from './api.js'
import { useAuth } from './auth.jsx'
import { addMonths, monthName, thisMonth } from './format.js'
import { useSubmit } from './hooks.js'

/** Top bar + menu around every logged-in page. The menu only shows what the role may use. */
export function Layout() {
  const { user, isTreasurer, logout } = useAuth()
  const links = isTreasurer
    ? [['/', 'Dashboard'], ['/apartments', 'Apartments'], ['/expenses', 'Expenses'], ['/months', 'Monthly dues'], ['/spending', 'Spending']]
    : [['/', 'My statement'], ['/expenses', 'Expenses'], ['/spending', 'Spending']]

  return (
    <>
      <header className="topbar">
        <div className="topbar-row">
          <span className="brand">Binaye</span>
          <span className="who">{user.fullName} <small>{user.role}</small></span>
          <button className="link light" onClick={() => logout()}>Log out</button>
        </div>
        <nav>
          {links.map(([to, label]) => <NavLink key={to} to={to} end={to === '/'}>{label}</NavLink>)}
        </nav>
      </header>
      <main><Outlet /></main>
    </>
  )
}

/** Centered card for the pages you see before logging in. */
export function AuthCard({ title, intro, children }) {
  return (
    <div className="auth">
      <div className="auth-side">
        <span className="brand">Binaye</span>
        <p>Shared building expenses, split fairly to the cent.</p>
      </div>
      <div className="auth-main">
        <h1>{title}</h1>
        {intro && <p className="muted">{intro}</p>}
        {children}
      </div>
    </div>
  )
}

/** Label + input + error text. Pass `children` to use a select or another control. */
export function Field({ label, error, hint, children, ...inputProps }) {
  const id = useId()
  const shared = { id, 'aria-invalid': !!error, 'aria-describedby': error || hint ? `${id}-note` : undefined }
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children ? children(shared) : <input {...shared} {...inputProps} />}
      {(error || hint) && <small id={`${id}-note`} className={error ? 'error-text' : 'muted'}>{error || hint}</small>}
    </div>
  )
}

/** The message of a failed request. Errors already shown under a field are not repeated. */
export function ErrorBox({ error, shownFields = [] }) {
  if (!error) return null
  const names = Object.keys(error.fields ?? {})
  if (names.length > 0 && names.every((name) => shownFields.includes(name))) return null
  const extra = names.filter((name) => !shownFields.includes(name)).map((name) => error.fields[name])
  return <p className="alert bad" role="alert">{extra.length > 0 ? extra.join(' ') : error.message}</p>
}

/** Shows "Loading…" or the error until the data is there. */
export function Loaded({ state, children }) {
  if (state.error) return <ErrorBox error={state.error} />
  if (!state.data) return <p className="muted" role="status">Loading…</p>
  return children(state.data)
}

/** Pop-up window, built on the browser's own <dialog> (handles Escape and keyboard focus). */
export function Modal({ title, onClose, children }) {
  const ref = useRef(null)
  useEffect(() => {
    const dialog = ref.current
    if (!dialog.open) dialog.showModal()
    return () => dialog.close()
  }, [])
  return (
    <dialog ref={ref} aria-label={title} onCancel={(e) => { e.preventDefault(); onClose() }}>
      <div className="modal-head">
        <h2>{title}</h2>
        <button type="button" className="close" aria-label="Close" onClick={onClose}>×</button>
      </div>
      {children}
    </dialog>
  )
}

export function MonthPicker({ month, onChange }) {
  return (
    <div className="month-picker">
      <button type="button" aria-label="Previous month" disabled={month <= '2024-01'} onClick={() => onChange(addMonths(month, -1))}>‹</button>
      <strong aria-live="polite">{monthName(month)}</strong>
      <button type="button" aria-label="Next month" disabled={month >= thisMonth()} onClick={() => onChange(addMonths(month, 1))}>›</button>
    </div>
  )
}

/** Asks for the required reason before reversing an expense or a payment (BR-05). */
export function ReverseDialog({ title, explanation, url, onDone, onClose }) {
  const [reason, setReason] = useState('')
  const { submit, busy, error, fields } = useSubmit(async () => {
    await api.post(url, { reason })
    onDone()
  })
  return (
    <Modal title={title} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        <p>{explanation}</p>
        <Field label="Reason" value={reason} onChange={(e) => setReason(e.target.value)} maxLength={200}
          placeholder="For example: Entered by mistake" error={fields.reason} autoFocus />
        <ErrorBox error={error} shownFields={['reason']} />
        <div className="actions">
          <button type="button" className="plain" onClick={onClose}>Cancel</button>
          <button className="danger" disabled={busy}>{busy ? 'Reversing…' : 'Reverse'}</button>
        </div>
      </form>
    </Modal>
  )
}

/** Downloads the receipt through the API (which checks the login) and shows it. */
export function ReceiptDialog({ expense, onClose }) {
  const [url, setUrl] = useState(null)
  const [error, setError] = useState(null)
  useEffect(() => {
    let objectUrl = null
    let closed = false
    api.get(`/api/expenses/${expense.id}/receipt`, { responseType: 'blob' })
      .then((blob) => {
        if (closed) return
        objectUrl = URL.createObjectURL(blob)
        setUrl(objectUrl)
      })
      .catch(() => setError({ message: 'The receipt could not be loaded.' }))
    return () => { closed = true; if (objectUrl) URL.revokeObjectURL(objectUrl) }
  }, [expense.id])
  return (
    <Modal title={`Receipt: ${expense.vendor}`} onClose={onClose}>
      <ErrorBox error={error} />
      {url ? <img className="receipt" src={url} alt={`Receipt from ${expense.vendor}`} /> : !error && <p className="muted">Loading…</p>}
    </Modal>
  )
}
