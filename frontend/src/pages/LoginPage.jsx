import { useState } from 'react'
import { Link, Navigate, useLocation } from 'react-router-dom'
import { useAuth } from '../auth.jsx'
import { AuthCard, ErrorBox, Field } from '../components.jsx'
import { useSubmit } from '../hooks.js'

export default function LoginPage() {
  const { user, login, notice } = useAuth()
  const location = useLocation()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const { submit, busy, error, fields } = useSubmit(() => login(email, password))

  // As soon as the login succeeds, go to the page that was asked for, or home.
  if (user) return <Navigate to={location.state?.from ?? '/'} replace />

  return (
    <AuthCard title="Log in">
      {notice && <p className="alert">{notice}</p>}
      <form onSubmit={submit} noValidate>
        <Field label="Email" type="email" autoComplete="username" value={email} error={fields.email}
          onChange={(e) => setEmail(e.target.value)} />
        <Field label="Password" type="password" autoComplete="current-password" value={password} error={fields.password}
          onChange={(e) => setPassword(e.target.value)} />
        <ErrorBox error={error} shownFields={['email', 'password']} />
        <button disabled={busy}>{busy ? 'Logging in…' : 'Log in'}</button>
      </form>
      {busy && <p className="muted">The first visit can take up to a minute while the database wakes up.</p>}
      <p>Are you a treasurer? <Link to="/register">Register your building</Link></p>
      <p className="muted">Residents join with the invitation link sent by their treasurer.</p>
    </AuthCard>
  )
}
