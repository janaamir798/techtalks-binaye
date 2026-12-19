import { useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router-dom'
import api from '../api.js'
import { useAuth } from '../auth.jsx'
import { AuthCard, ErrorBox, Field } from '../components.jsx'
import { useSubmit } from '../hooks.js'

/** Opened from the invitation link: /accept-invitation?token=... */
export default function AcceptInvitePage() {
  const { startSession } = useAuth()
  const [params] = useSearchParams()
  const [done, setDone] = useState(false)
  const [form, setForm] = useState({ fullName: '', email: '', password: '' })
  const { submit, busy, error, fields } = useSubmit(async () => {
    // The answer contains a login token, so the resident is logged in straight away.
    startSession(await api.post('/api/auth/accept-invitation', { token: params.get('token') ?? '', ...form }))
    setDone(true)
  })
  const bind = (name) => ({
    value: form[name],
    error: fields[name],
    onChange: (e) => setForm({ ...form, [name]: e.target.value }),
  })

  if (done) return <Navigate to="/" replace />

  if (!params.get('token') || error?.code === 'INVITATION_INVALID') {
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
