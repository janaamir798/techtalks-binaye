import { useState } from 'react'
import { Link, Navigate } from 'react-router-dom'
import api from '../api.js'
import { useAuth } from '../auth.jsx'
import { AuthCard, ErrorBox, Field } from '../components.jsx'
import { useSubmit } from '../hooks.js'

export default function RegisterPage() {
  const { user, login } = useAuth()
  const [form, setForm] = useState({ fullName: '', email: '', password: '', buildingName: '', city: '' })
  const { submit, busy, error, fields } = useSubmit(async () => {
    await api.post('/api/auth/register', form)
    await login(form.email, form.password)
  })
  const bind = (name) => ({
    value: form[name],
    error: fields[name],
    onChange: (e) => setForm({ ...form, [name]: e.target.value }),
  })

  if (user) return <Navigate to="/apartments" replace />

  return (
    <AuthCard title="Register your building" intro="For the treasurer. You can invite the residents afterwards.">
      <form onSubmit={submit} noValidate>
        <Field label="Your full name" autoComplete="name" {...bind('fullName')} />
        <Field label="Building name" {...bind('buildingName')} />
        <Field label="City" {...bind('city')} />
        <Field label="Email" type="email" autoComplete="username" {...bind('email')} />
        <Field label="Password" type="password" autoComplete="new-password"
          hint="At least 8 characters, with a letter and a number." {...bind('password')} />
        <ErrorBox error={error} shownFields={Object.keys(form)} />
        <button disabled={busy}>{busy ? 'Creating…' : 'Create account'}</button>
      </form>
      <p>Already registered? <Link to="/login">Log in</Link></p>
    </AuthCard>
  )
}
