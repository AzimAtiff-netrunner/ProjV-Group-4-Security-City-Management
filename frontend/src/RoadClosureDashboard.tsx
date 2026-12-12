import { useEffect, useId, useMemo, useState, type ReactNode } from 'react'
import './RoadClosureDashboard.css'
import {
  emptyRoadClosureForm,
  toRoadClosureRequest,
  validateRoadClosureForm,
  type RoadClosureFormErrors,
  type RoadClosureFormState,
  type RoadClosureRequest,
} from './roadClosureForm'
import {
  clearKnownClosure,
  getKnownClosure,
  setKnownClosure,
  type KnownClosure,
} from './roadClosureStore'

interface Call {
  id: string
  location: string
  callType: string
  description: string
  status: string
  receivedAt: string
}

/** What the Security service returns for every road-closure operation, success or not. */
interface PoliceVehicle {
  id: string
  callsign: string
  licensePlate: string
  status: string
}

async function requestVehicles(): Promise<PoliceVehicle[]> {
  const response = await fetch('/api/security/v1/vehicles?page=1&pageSize=100', {
    credentials: 'include',
  })
  if (!response.ok) return []
  const result = await response.json()
  return Array.isArray(result) ? result : result.items ?? []
}

async function dispatchPoliceVehicle(vehicle: PoliceVehicle): Promise<PoliceVehicle> {
  const response = await fetch(`/api/security/v1/vehicles/${vehicle.id}`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      callsign: vehicle.callsign,
      licensePlate: vehicle.licensePlate,
      status: 'Dispatched',
    }),
  })
  const body: unknown = await response.json().catch(() => null)
  if (!response.ok) {
    throw new Error(messageFrom(body, `Could not dispatch vehicle (${response.status}).`))
  }
  return body as PoliceVehicle
}

interface ClosureResult {
  success: boolean
  httpStatusCode: number
  externalId: string
  responseBody: string | null
  errorMessage: string | null
  transportRoadClosureId: number | null
}

type ClosureAction = 'create' | 'update' | 'resolve'

const callsUrl = '/api/security/v1/calls?page=1&pageSize=100'

const closureUrl = (callId: string, action: ClosureAction) =>
  `/api/security/v1/calls/${callId}/road-closures${action === 'resolve' ? '/resolve' : ''}`

const closureMethod: Record<ClosureAction, string> = {
  create: 'POST',
  update: 'PUT',
  resolve: 'POST',
}

function formatTime(value: string) {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? value : date.toLocaleString()
}

function messageFrom(body: unknown, fallback: string): string {
  if (body && typeof body === 'object') {
    const record = body as Record<string, unknown>
    if (typeof record.message === 'string') return record.message
    if (typeof record.errorMessage === 'string') return record.errorMessage

    if (record.errors && typeof record.errors === 'object') {
      const first = Object.values(record.errors as Record<string, string[]>)[0]
      if (first?.[0]) return first[0]
    }
  }
  return fallback
}

/** Sends one operation. Failed operations still return a ClosureResult with the service's reason. */
async function sendClosure(
  callId: string,
  action: ClosureAction,
  payload: RoadClosureRequest
): Promise<ClosureResult> {
  const response = await fetch(closureUrl(callId, action), {
    method: closureMethod[action],
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  })

  const body: unknown = await response.json().catch(() => null)

  if (response.status === 401) throw new Error('Your session has ended. Sign in again.')
  if (response.status === 403) {
    throw new Error('Only Security Administrators can send road closures to Transport.')
  }
  if (response.status === 404) throw new Error(messageFrom(body, 'That call no longer exists.'))
  if (response.status === 400) throw new Error(messageFrom(body, 'Some fields are invalid.'))

  if (body && typeof body === 'object' && 'success' in body) return body as ClosureResult

  throw new Error(
    messageFrom(body, `Unexpected response from the Security service (${response.status}).`)
  )
}

async function requestCalls(): Promise<Call[]> {
  const response = await fetch(callsUrl, { credentials: 'include' })

  if (!response.ok) {
    throw new Error(`Could not load 9-1-1 calls (${response.status}).`)
  }

  const result = await response.json()
  return Array.isArray(result) ? result : result.items ?? []
}

interface EmergencyForwardResult {
  forwardingId: string
  callId: string
  targetService: string
  status: string
  externalReferenceId: string | null
  errorMessage: string | null
  attemptedAtUtc: string
  attemptCount: number
}

async function sendEmergencyForward(
  call: Call,
  targetService: 'EMS' | 'Fire',
  dispatcherNotes: string
): Promise<EmergencyForwardResult> {
  const response = await fetch(`/api/security/v1/calls/${call.id}/forward`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({
      callId: call.id,
      targetService,
      incidentType: targetService === 'EMS' ? 'Medical' : 'Fire',
      address: call.location,
      dispatcherNotes: dispatcherNotes.trim() || call.description,
    }),
  })

  const body: unknown = await response.json().catch(() => null)
  if (body && typeof body === 'object' && 'status' in body) {
    return body as EmergencyForwardResult
  }

  throw new Error(messageFrom(body, `Emergency forwarding failed (${response.status}).`))
}

export default function RoadClosureDashboard() {
  const [calls, setCalls] = useState<Call[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [filter, setFilter] = useState('')
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [, setClosureVersion] = useState(0) // re-renders the list badges when a closure changes
  const [drafts, setDrafts] = useState<Record<string, RoadClosureFormState>>({})

  useEffect(() => {
    let cancelled = false

    requestCalls()
      .then(items => {
        if (!cancelled) setCalls(items)
      })
      .catch((err: unknown) => {
        if (!cancelled) setError(err instanceof Error ? err.message : 'An unexpected error occurred.')
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })

    return () => {
      cancelled = true
    }
  }, [])

  const refreshCalls = async () => {
    setLoading(true)
    setError('')

    try {
      setCalls(await requestCalls())
    } catch (err) {
      setError(err instanceof Error ? err.message : 'An unexpected error occurred.')
    } finally {
      setLoading(false)
    }
  }

  const visibleCalls = useMemo(() => {
    const query = filter.trim().toLowerCase()
    if (!query) return calls
    return calls.filter(call =>
      `${call.location} ${call.description} ${call.callType}`.toLowerCase().includes(query)
    )
  }, [calls, filter])

  const selectedCall = calls.find(call => call.id === selectedId) ?? null

  return (
    <section className="closure-dashboard">
      <div className="closure-heading-row">
        <div>
          <h2>Road Closures</h2>
          <p className="closure-subtitle">
            Send a road closure to Transport for a 9-1-1 call, then update or resolve it.
          </p>
        </div>
        <button
          className="refresh-button"
          onClick={() => void refreshCalls()}
          disabled={loading}
        >
          {loading ? 'Loading...' : 'Refresh Calls'}
        </button>
      </div>

      {error && <div className="error-message" role="alert">{error}</div>}

      <div className="closure-content-grid">
        <div className="closure-panel">
          <h3>9-1-1 Calls</h3>
          <label className="closure-filter" htmlFor="closure-call-filter">
            <span className="closure-sr-only">Filter calls</span>
            <input
              id="closure-call-filter"
              type="search"
              placeholder="Filter by place or description"
              value={filter}
              onChange={event => setFilter(event.target.value)}
            />
          </label>

          {loading && calls.length === 0 ? (
            <p className="closure-empty">Loading calls...</p>
          ) : visibleCalls.length === 0 ? (
            <p className="closure-empty">
              {filter ? 'No calls match that filter.' : 'There are no 9-1-1 calls yet.'}
            </p>
          ) : (
            <div className="closure-call-list">
              {visibleCalls.map(call => {
                const known = getKnownClosure(call.id)
                return (
                  <button
                    key={call.id}
                    type="button"
                    className={`closure-call-row${call.id === selectedId ? ' selected' : ''}`}
                    onClick={() => setSelectedId(call.id)}
                    aria-pressed={call.id === selectedId}
                  >
                    <span className="closure-call-copy">
                      <strong>{call.location}</strong>
                      <small>{call.description}</small>
                      <small>
                        {call.callType} Â· {call.status} Â· {formatTime(call.receivedAt)}
                      </small>
                    </span>
                    {known && (
                      <span className={`closure-badge ${known.status}`}>
                        {known.status === 'resolved' ? 'Resolved' : 'Sent'}
                      </span>
                    )}
                  </button>
                )
              })}
            </div>
          )}
        </div>

        <div className="closure-panel">
          {selectedCall ? (
            <ClosureEditor
              key={selectedCall.id}
              call={selectedCall}
              initialForm={
                drafts[selectedCall.id] ?? {
                  ...emptyRoadClosureForm,
                  title: `Road closure at ${selectedCall.location}`,
                }
              }
              onDraftChange={form =>
                setDrafts(current => ({ ...current, [selectedCall.id]: form }))
              }
              onClosureChange={() => setClosureVersion(version => version + 1)}
            />
          ) : (
            <div className="closure-empty-state">
              <h3>Select a call</h3>
              <p>
                Choose a 9-1-1 call to send its road closure to Transport, or to update or resolve
                a closure you already sent.
              </p>
            </div>
          )}
        </div>
      </div>
    </section>
  )
}

interface FieldProps {
  label: string
  error?: string
  hint?: string
  children: (props: { id: string; describedBy?: string; invalid: boolean }) => ReactNode
}

function Field({ label, error, hint, children }: FieldProps) {
  const id = useId()
  const describedBy = error ? `${id}-error` : hint ? `${id}-hint` : undefined

  return (
    <div className="closure-field">
      <label htmlFor={id}>{label}</label>
      {children({ id, describedBy, invalid: Boolean(error) })}
      {error ? (
        <p className="closure-field-error" id={`${id}-error`}>{error}</p>
      ) : hint ? (
        <p className="closure-field-hint" id={`${id}-hint`}>{hint}</p>
      ) : null}
    </div>
  )
}

interface ClosureEditorProps {
  call: Call
  initialForm: RoadClosureFormState
  onDraftChange: (form: RoadClosureFormState) => void
  onClosureChange: () => void
}

function ClosureEditor({ call, initialForm, onDraftChange, onClosureChange }: ClosureEditorProps) {
  const [form, setForm] = useState<RoadClosureFormState>(initialForm)
  const [errors, setErrors] = useState<RoadClosureFormErrors>({})
  const [known, setKnown] = useState<KnownClosure | undefined>(() => getKnownClosure(call.id))
  const [busy, setBusy] = useState<ClosureAction | null>(null)
  const [confirmingResolve, setConfirmingResolve] = useState(false)
  const [success, setSuccess] = useState('')
  const [failure, setFailure] = useState('')

  const [vehicles, setVehicles] = useState<PoliceVehicle[]>([])
  const [selectedVehicleId, setSelectedVehicleId] = useState('')
  const [dispatchBusy, setDispatchBusy] = useState(false)
  const [dispatchMsg, setDispatchMsg] = useState('')
  const [dispatchErr, setDispatchErr] = useState('')

  const eligibleVehicles = vehicles.filter(
    v => v.status === 'Available' || v.status === 'OnPatrol'
  )

  useEffect(() => {
    void requestVehicles().then(list => {
      setVehicles(list)
      const firstReady = list.find(v => v.status === 'Available' || v.status === 'OnPatrol')
      setSelectedVehicleId(firstReady ? firstReady.id : '')
    })
  }, [call.id])

  async function assignPoliceVehicle() {
    const target = eligibleVehicles.find(v => v.id === selectedVehicleId)
    if (!target) {
      setDispatchErr('Only Available or OnPatrol vehicles can be dispatched.')
      return
    }
    setDispatchErr('')
    setDispatchMsg('')
    setDispatchBusy(true)
    try {
      const updated = await dispatchPoliceVehicle(target)
      const nextList = vehicles.map(v => (v.id === updated.id ? updated : v))
      setVehicles(nextList)
      const nextReady = nextList.find(v => v.status === 'Available' || v.status === 'OnPatrol')
      setSelectedVehicleId(nextReady ? nextReady.id : '')
      setDispatchMsg(`Dispatched ${updated.callsign} (${updated.licensePlate}) to ${call.location}.`)
    } catch (err) {
      setDispatchErr(err instanceof Error ? err.message : 'Failed to dispatch police vehicle.')
    } finally {
      setDispatchBusy(false)
    }
  }

  const [emBusy, setEmBusy] = useState<'EMS' | 'Fire' | null>(null)
  const [emNotes, setEmNotes] = useState('')
  const [emResult, setEmResult] = useState<EmergencyForwardResult | null>(null)
  const [emError, setEmError] = useState('')

  async function forwardToEmergency(targetService: 'EMS' | 'Fire') {
    setEmError('')
    setEmBusy(targetService)
    try {
      const result = await sendEmergencyForward(call, targetService, emNotes)
      setEmResult(result)
      if (result.status !== 'Forwarded') {
        setEmError(result.errorMessage ?? `Emergency service returned status: ${result.status}`)
      }
    } catch (err) {
      setEmError(err instanceof Error ? err.message : 'Emergency forwarding failed.')
    } finally {
      setEmBusy(null)
    }
  }

  const setField = (key: keyof RoadClosureFormState) => (event: { target: { value: string } }) => {
    const next = { ...form, [key]: event.target.value }
    setForm(next)
    onDraftChange(next)
    if (errors[key]) setErrors(current => ({ ...current, [key]: undefined }))
  }

  const remember = (closure: KnownClosure) => {
    setKnownClosure(call.id, closure)
    setKnown(closure)
    onClosureChange()
  }

  const forget = () => {
    clearKnownClosure(call.id)
    setKnown(undefined)
    onClosureChange()
  }

  function handleResult(action: ClosureAction, result: ClosureResult) {
    const transportId = result.transportRoadClosureId

    if (result.success && transportId) {
      remember({ transportId, status: action === 'resolve' ? 'resolved' : 'active' })
      setSuccess(
        action === 'create'
          ? `Sent to Transport as closure #${transportId}.`
          : action === 'update'
            ? `Closure #${transportId} updated in Transport.`
            : `Closure #${transportId} resolved in Transport.`
      )
      return
    }

    // Create was refused because Transport already has a closure for this call: adopt its id.
    if (action === 'create' && result.httpStatusCode === 409 && transportId) {
      remember({ transportId, status: known?.status ?? 'unknown' })
      setFailure(
        `Transport already has closure #${transportId} for this call. Use Save changes or Resolve closure instead.`
      )
      return
    }

    // Update or resolve was refused because Security has no closure for this call: our memory was stale.
    if (action !== 'create' && result.httpStatusCode === 409) {
      forget()
      setFailure('Security has no Transport closure recorded for this call. Send it to Transport first.')
      return
    }

    // Transport created it but Security could not save the id: keep the id visible so it can be recovered.
    if (transportId) remember({ transportId, status: 'unknown' })

    setFailure(result.errorMessage ?? `The Transport request failed (${result.httpStatusCode}).`)
  }

  async function run(action: ClosureAction) {
    setConfirmingResolve(false)
    setSuccess('')
    setFailure('')

    const found = validateRoadClosureForm(form)
    setErrors(found)
    if (Object.keys(found).length > 0) {
      setFailure('Fix the highlighted fields, then try again.')
      return
    }

    setBusy(action)
    try {
      handleResult(action, await sendClosure(call.id, action, toRoadClosureRequest(form)))
    } catch (err) {
      setFailure(err instanceof Error ? err.message : 'The request failed.')
    } finally {
      setBusy(null)
    }
  }

  const resolved = known?.status === 'resolved'
  const working = busy !== null
  const stage = !known ? 0 : resolved ? 2 : 1
  const steps = ['Not sent', 'Active in Transport', 'Resolved']

  return (
    <div className="closure-editor">
            <div className="closure-editor-title">
        <h3>{call.location}</h3>
        <p>{call.description}</p>
        <small>
          Call {call.id.slice(0, 8)} · {call.callType} · {call.status}
        </small>
      </div>

      <fieldset className="closure-form" disabled={dispatchBusy}>
        <legend>Police Unit Dispatch</legend>
        <div className="closure-field">
          <label htmlFor={`police-unit-${call.id}`}>Assign patrol vehicle</label>
          <select
            id={`police-unit-${call.id}`}
            value={selectedVehicleId}
            onChange={e => setSelectedVehicleId(e.target.value)}
          >
            {eligibleVehicles.length === 0 ? (
              <option value="">No available or on-patrol vehicles</option>
            ) : (
              eligibleVehicles.map(v => (
                <option key={v.id} value={v.id}>
                  {v.callsign} ({v.licensePlate}) - {v.status}
                </option>
              ))
            )}
          </select>
        </div>
        <div className="closure-actions">
          <button
            type="button"
            className="submit-button"
            disabled={dispatchBusy || eligibleVehicles.length === 0 || !selectedVehicleId}
            onClick={() => void assignPoliceVehicle()}
          >
            {dispatchBusy ? 'Dispatching...' : 'Dispatch Police Car'}
          </button>
        </div>
        {dispatchErr && <div className="error-message" role="alert">{dispatchErr}</div>}
        {dispatchMsg && <div className="success-message" role="status">{dispatchMsg}</div>}
      </fieldset>

      <fieldset className="closure-form" disabled={emBusy !== null}>
        <legend>Emergency Services Dispatch (EMS / Fire)</legend>
        <div className="closure-field">
          <label htmlFor={`em-notes-${call.id}`}>Dispatcher notes (optional)</label>
          <input
            id={`em-notes-${call.id}`}
            type="text"
            placeholder={call.description || 'Notes for EMS / Fire responders'}
            value={emNotes}
            onChange={e => setEmNotes(e.target.value)}
          />
        </div>
        <div className="closure-actions">
          <button
            type="button"
            className="submit-button"
            onClick={() => void forwardToEmergency('EMS')}
          >
            {emBusy === 'EMS' ? 'Sending to EMS...' : 'Send to EMS'}
          </button>
          <button
            type="button"
            className="closure-resolve-button solid"
            onClick={() => void forwardToEmergency('Fire')}
          >
            {emBusy === 'Fire' ? 'Sending to Fire...' : 'Send to Fire'}
          </button>
        </div>
        {emError && <div className="error-message" role="alert">{emError}</div>}
        {emResult && emResult.status === 'Forwarded' && (
          <div className="success-message" role="status">
            Forwarded to {emResult.targetService} · Ref: {emResult.externalReferenceId} (Attempt #{emResult.attemptCount})
          </div>
        )}
      </fieldset>

      <ol className="closure-lifecycle" aria-label="Closure status">
        {steps.map((label, index) => (
          <li
            key={label}
            className={index === stage ? 'current' : index < stage ? 'done' : ''}
            aria-current={index === stage ? 'step' : undefined}
          >
            <span>{label}</span>
            {index === stage && known && (
              <small>
                Transport closure #{known.transportId}
                {known.status === 'unknown' ? ' (status unconfirmed)' : ''}
              </small>
            )}
          </li>
        ))}
      </ol>

      {failure && <div className="error-message" role="alert">{failure}</div>}
      {success && <div className="success-message" role="status">{success}</div>}

      <form className="closure-form" noValidate onSubmit={event => event.preventDefault()}>
        <fieldset disabled={working}>
          <legend>Closure</legend>
          <Field label="Title" error={errors.title}>
            {p => (
              <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                value={form.title} onChange={setField('title')} maxLength={200} />
            )}
          </Field>
          <Field
            label="What is closed and why"
            error={errors.description}
            hint="Transit planners read this. Say which lanes or directions are blocked."
          >
            {p => (
              <textarea id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                rows={3} value={form.description} onChange={setField('description')} maxLength={2000} />
            )}
          </Field>
          <div className="closure-row">
            <Field label="Starts" error={errors.startTime}>
              {p => (
                <input id={p.id} type="datetime-local" aria-describedby={p.describedBy}
                  aria-invalid={p.invalid} value={form.startTime} onChange={setField('startTime')} />
              )}
            </Field>
            <Field label="Ends" error={errors.endTime} hint="Leave empty if unknown.">
              {p => (
                <input id={p.id} type="datetime-local" aria-describedby={p.describedBy}
                  aria-invalid={p.invalid} value={form.endTime} onChange={setField('endTime')} />
              )}
            </Field>
          </div>
        </fieldset>

        <fieldset disabled={working}>
          <legend>Address in Waterloo</legend>
          <div className="closure-row closure-row-address">
            <Field label="Street number" error={errors.streetNumber}>
              {p => (
                <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                  value={form.streetNumber} onChange={setField('streetNumber')} maxLength={10} />
              )}
            </Field>
            <Field label="Street name" error={errors.streetName}>
              {p => (
                <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                  value={form.streetName} onChange={setField('streetName')} maxLength={100} />
              )}
            </Field>
            <Field label="Postal code" error={errors.postalCode}>
              {p => (
                <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                  value={form.postalCode} onChange={setField('postalCode')} placeholder="N2J 2X3" />
              )}
            </Field>
          </div>
        </fieldset>

        <details className="closure-more">
          <summary>Affected area and transit details</summary>
          <fieldset disabled={working}>
            <Field label="Affected area" error={errors.affectedArea}>
              {p => (
                <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                  value={form.affectedArea} onChange={setField('affectedArea')} maxLength={500} />
              )}
            </Field>
            <Field label="Affected segments" hint="One road segment per line.">
              {p => (
                <textarea id={p.id} aria-describedby={p.describedBy} rows={2}
                  value={form.affectedSegments} onChange={setField('affectedSegments')} />
              )}
            </Field>
            <div className="closure-row closure-row-3">
              <Field label="Latitude" error={errors.latitude}>
                {p => (
                  <input id={p.id} inputMode="decimal" aria-describedby={p.describedBy}
                    aria-invalid={p.invalid} value={form.latitude} onChange={setField('latitude')} />
                )}
              </Field>
              <Field label="Longitude" error={errors.longitude}>
                {p => (
                  <input id={p.id} inputMode="decimal" aria-describedby={p.describedBy}
                    aria-invalid={p.invalid} value={form.longitude} onChange={setField('longitude')} />
                )}
              </Field>
              <Field label="Radius (metres)" error={errors.radiusMeters}>
                {p => (
                  <input id={p.id} inputMode="numeric" aria-describedby={p.describedBy}
                    aria-invalid={p.invalid} value={form.radiusMeters} onChange={setField('radiusMeters')} />
                )}
              </Field>
            </div>
            <div className="closure-row closure-row-4">
              <Field label="Route IDs" error={errors.routeIds}>
                {p => (
                  <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                    value={form.routeIds} onChange={setField('routeIds')} placeholder="12, 14" />
                )}
              </Field>
              <Field label="Stop IDs" error={errors.stopIds}>
                {p => (
                  <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                    value={form.stopIds} onChange={setField('stopIds')} />
                )}
              </Field>
              <Field label="Trip IDs" error={errors.tripIds}>
                {p => (
                  <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                    value={form.tripIds} onChange={setField('tripIds')} />
                )}
              </Field>
              <Field label="Vehicle IDs" error={errors.vehicleIds}>
                {p => (
                  <input id={p.id} aria-describedby={p.describedBy} aria-invalid={p.invalid}
                    value={form.vehicleIds} onChange={setField('vehicleIds')} />
                )}
              </Field>
            </div>
          </fieldset>
        </details>

        <div className="closure-actions">
          {!known ? (
            <button type="button" className="submit-button" disabled={working}
              onClick={() => void run('create')}>
              {busy === 'create' ? 'Sending...' : 'Send to Transport'}
            </button>
          ) : (
            <>
              <button type="button" className="submit-button" disabled={working || resolved}
                onClick={() => void run('update')}>
                {busy === 'update' ? 'Saving...' : 'Save changes'}
              </button>
              {!confirmingResolve ? (
                <button type="button" className="closure-resolve-button"
                  disabled={working || resolved} onClick={() => setConfirmingResolve(true)}>
                  Resolve closure
                </button>
              ) : (
                <span className="closure-confirm">
                  <button type="button" className="closure-resolve-button solid" disabled={working}
                    onClick={() => void run('resolve')}>
                    {busy === 'resolve' ? 'Resolving...' : 'Yes, resolve it'}
                  </button>
                  <button type="button" className="closure-cancel-button"
                    onClick={() => setConfirmingResolve(false)}>
                    Keep open
                  </button>
                </span>
              )}
            </>
          )}
        </div>

        {resolved && (
          <p className="closure-note">
            This closure is resolved, so it can no longer be edited from here.
          </p>
        )}
      </form>
    </div>
  )
}

