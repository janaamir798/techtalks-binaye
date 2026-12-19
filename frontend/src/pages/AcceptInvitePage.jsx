import { useEffect, useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import api from '../api.js'
import { useAuth } from '../auth.jsx'
import { AuthCard, ErrorBox, Field } from '../components.jsx'
import { useSubmit } from '../hooks.js'

/** Opened from the invitation link: /accept-invitation?token=... */
export default function AcceptInvitePage() {
  const { startSession } = useAuth()
  const [params] = useSearchParams()
  const token = params.get('token') ?? ''
  const [done, setDone] = useState(false)
  const [link, setLink] = useState(token ? 'checking' : 'invalid') // then 'valid' or 'invalid'
  const [form, setForm] = useState({ fullName: '', email: '', password: '' })
  const { submit, busy, error, fields } = useSubmit(async () => {
    // The answer contains a login token, so the resident is logged in straight away.
    startSession(await api.post('/api/auth/accept-invitation', { token, ...form }))
    setDone(true)
  })

  // Check the link as soon as it is opened. If the check itself fails (no connection), show the form:
  // the API checks the link again when the account is created.
  useEffect(() => {
    if (!token) return
    api.post('/api/auth/check-invitation', { token })
      .then(() => setLink('valid'))
      .catch((failure) => setLink(failure.code === 'INVITATION_INVALID' ? 'invalid' : 'valid'))
  }, [token])

  const bind = (name) => ({
    value: form[name],
    error: fields[name],
    onChange: (e) => setForm({ ...form, [name]: e.target.value }),
  })

  if (done) return <Navigate to="/" replace />

  if (link === 'checking') return <AuthCard title="Invitation"><p className="muted" role="status">Checking your invitation…</p></AuthCard>

  if (link === 'invalid' || error?.code === 'INVITATION_INVALID') {
    return (
      <AuthCard title="Invitation">
        <p className="alert bad" role="alert">This invitation is no longer valid</p>
        <p>Ask your treasurer for a new link, or <Link to="/login">log in</Link> if you already have an account.</p>
      </AuthCard>
    )
  }

  return (
    <AuthCard title="Join your building" intro="Create your account to see what your apartment owes and why.">
      <form onSubmit={submit} noValidate>
        <Field label="Your full name" autoComplete="name" {...bind('fullName')} />
        <Field label="Email" type="email" autoComplete="username" {...bind('email')} />
        <Field label="Password" type="password" autoComplete="new-password"
          hint="At least 8 characters, with a letter and a number." {...bind('password')} />
        <ErrorBox error={error} shownFields={Object.keys(form)} />
        <button disabled={busy}>{busy ? 'Creating…' : 'Create account'}</button>
      </form>
    </AuthCard>
  )
}
