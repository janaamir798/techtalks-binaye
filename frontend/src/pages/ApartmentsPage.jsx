import { useState } from 'react'
import { Link } from 'react-router-dom'
import api from '../api.js'
import { Empty, ErrorBox, Field, Loaded, Modal } from '../components.jsx'
import { useLoad, useSubmit } from '../hooks.js'
import { Icon } from '../icons.jsx'

export default function ApartmentsPage() {
  const state = useLoad('/api/apartments')
  const [editing, setEditing] = useState(null) // null = closed, {} = new apartment, otherwise the one to edit
  const [inviting, setInviting] = useState(null)

  return (
    <>
      <div className="page-head">
        <h1>Apartments</h1>
        <button onClick={() => setEditing({})}><Icon name="add" />Add apartment</button>
      </div>
      <Loaded state={state}>
        {({ apartments }) => (
          <>
            {apartments.length === 0 && (
              <Empty>No apartments yet. Add each one with its share units, for example 2 for a large apartment and 1 for a small one.</Empty>
            )}
            <ul className="rows">
              {apartments.map((a) => (
                <li key={a.id} className="row">
                  <span className="grow">
                    <strong><Link to={`/apartments/${a.id}`}>Apartment {a.number}</Link></strong>
                    <small className="muted">{a.occupantType}, {a.shareUnits} share {a.shareUnits === 1 ? 'unit' : 'units'}</small>
                  </span>
                  {a.isActive ? <span className="amount">{a.sharePercent.toFixed(2)}%</span> : <span className="tag">Inactive</span>}
                  <span className="row-actions">
                    {a.isActive && <button className="plain" onClick={() => setInviting(a)}><Icon name="invite" />Invite resident</button>}
                    <button className="plain" onClick={() => setEditing(a)}><Icon name="edit" />Edit</button>
                  </span>
                </li>
              ))}
            </ul>
          </>
        )}
      </Loaded>
      {editing && (
        <ApartmentDialog apartment={editing} onClose={() => setEditing(null)}
          onSaved={() => { setEditing(null); state.reload() }} />
      )}
      {inviting && <InviteDialog apartment={inviting} onClose={() => setInviting(null)} />}
    </>
  )
}

function ApartmentDialog({ apartment, onSaved, onClose }) {
  const isNew = !apartment.id
  const [form, setForm] = useState({
    number: apartment.number ?? '',
    shareUnits: String(apartment.shareUnits ?? 1),
    occupantType: apartment.occupantType ?? 'Owner',
    isActive: apartment.isActive ?? true,
  })
  const { submit, busy, error, fields } = useSubmit(async () => {
    // Anything that is not a whole number is sent as 0, which the API refuses with a clear message.
    const units = /^\d{1,4}$/.test(form.shareUnits.trim()) ? Number(form.shareUnits) : 0
    const body = { ...form, shareUnits: units }
    if (isNew) await api.post('/api/apartments', body)
    else await api.put(`/api/apartments/${apartment.id}`, body)
    onSaved()
  })

  return (
    <Modal title={isNew ? 'Add apartment' : `Edit apartment ${apartment.number}`} onClose={onClose}>
      <form onSubmit={submit} noValidate>
        {isNew && (
          <Field label="Number" placeholder="A or 3B" maxLength={10} value={form.number} error={fields.number}
            onChange={(e) => setForm({ ...form, number: e.target.value })} />
        )}
        <Field label="Share units" inputMode="numeric" value={form.shareUnits} error={fields.shareUnits}
          hint={isNew
            ? 'A whole number. An apartment with 2 units pays twice as much as one with 1.'
            : 'Changes apply only to months whose dues are not generated yet.'}
          onChange={(e) => setForm({ ...form, shareUnits: e.target.value })} />
        <Field label="Occupant" error={fields.occupantType}>
          {(props) => (
            <select {...props} value={form.occupantType} onChange={(e) => setForm({ ...form, occupantType: e.target.value })}>
              <option>Owner</option>
              <option>Tenant</option>
            </select>
          )}
        </Field>
        {!isNew && (
          <label className="check">
            <input type="checkbox" checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} />
            Active (an inactive apartment gets no new charges, and its residents can't log in)
          </label>
        )}
        <ErrorBox error={error} shownFields={['number', 'shareUnits', 'occupantType']} />
        <div className="actions">
          <button type="button" className="plain" onClick={onClose}>Cancel</button>
          <button disabled={busy}>{busy ? 'Saving…' : 'Save'}</button>
        </div>
      </form>
    </Modal>
  )
}

function InviteDialog({ apartment, onClose }) {
  const [link, setLink] = useState('')
  const [copied, setCopied] = useState(false)
  const create = useSubmit(async () => {
    setLink((await api.post(`/api/apartments/${apartment.id}/invitations`)).link)
  })

  async function copy() {
    try {
      await navigator.clipboard.writeText(link)
      setCopied(true)
    } catch {
      // The browser refused clipboard access: the link stays visible and can be copied by hand.
    }
  }

  return (
    <Modal title={`Invite a resident of apartment ${apartment.number}`} onClose={onClose}>
      <p>The link works once, for 7 days. Send it to the resident, for example on WhatsApp.</p>
      <ErrorBox error={create.error} />
      {link && <Field label="Invitation link" readOnly value={link} onFocus={(e) => e.target.select()} />}
      <div className="actions">
        {link
          ? <button onClick={copy}>{copied ? 'Copied' : 'Copy invite link'}</button>
          : <button disabled={create.busy} onClick={create.submit}>Create invite link</button>}
      </div>
    </Modal>
  )
}
