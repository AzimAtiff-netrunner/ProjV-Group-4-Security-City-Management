import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import RoadClosureDashboard from '../RoadClosureDashboard'

const call = {
  id: '11111111-1111-1111-1111-000000000008',
  location: 'Downtown transit terminal',
  callType: 'Police',
  description: 'Suspicious unattended bag.',
  status: 'Received',
  receivedAt: '2026-11-11T09:45:00Z',
}

function response(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => body,
    text: async () => '',
  } as Response
}

function result(overrides: Record<string, unknown> = {}) {
  return {
    success: true,
    httpStatusCode: 200,
    externalId: `SECURITY-${call.id.replaceAll('-', '')}`,
    responseBody: null,
    errorMessage: null,
    transportRoadClosureId: 4,
    ...overrides,
  }
}

type Handler = (url: string, method: string, body: Record<string, unknown>) => Response | undefined

function setupFetch(closureHandler?: Handler) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input)
    const method = init?.method ?? 'GET'
    const body = init?.body ? JSON.parse(String(init.body)) : {}

    if (url.split('?')[0].endsWith('/calls')) {
      return response({ items: [call], totalCount: 1 })
    }

    if (url.includes('/road-closures')) {
      return closureHandler?.(url, method, body) ?? response(result({ httpStatusCode: 201 }), 201)
    }

    return response({})
  })

  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

function closureCalls(fetchMock: ReturnType<typeof setupFetch>) {
  return fetchMock.mock.calls.filter(([url]) => String(url).includes('/road-closures'))
}

async function openCall() {
  fireEvent.click(await screen.findByRole('button', { name: /Downtown transit terminal/ }))
  await screen.findByRole('heading', { name: 'Downtown transit terminal', level: 3 })
}

function fillRequiredFields() {
  fireEvent.change(screen.getByLabelText('Street number'), { target: { value: '16' } })
  fireEvent.change(screen.getByLabelText('Street name'), { target: { value: 'Regina Street South' } })
  fireEvent.change(screen.getByLabelText('Postal code'), { target: { value: 'n2j 4a8' } })
  fireEvent.change(screen.getByLabelText('What is closed and why'), {
    target: { value: 'Both lanes closed while police clear the area.' },
  })
}

describe('RoadClosureDashboard', () => {
  beforeEach(() => localStorage.clear())
  afterEach(() => vi.unstubAllGlobals())

  it('loads 9-1-1 calls and asks the user to select one', async () => {
    const fetchMock = setupFetch()
    render(<RoadClosureDashboard />)

    expect(await screen.findByText('Downtown transit terminal')).toBeInTheDocument()
    expect(screen.getByText('Select a call')).toBeInTheDocument()
    expect(fetchMock).toHaveBeenCalledWith('/api/security/v1/calls?page=1&pageSize=100', {
      credentials: 'include',
    })
  })

  it('shows field errors and sends nothing when the form is invalid', async () => {
    const fetchMock = setupFetch()
    render(<RoadClosureDashboard />)
    await openCall()

    fireEvent.click(screen.getByRole('button', { name: 'Send to Transport' }))

    expect(await screen.findByText('Fix the highlighted fields, then try again.')).toBeInTheDocument()
    expect(screen.getByText('Enter the street number.')).toBeInTheDocument()
    expect(closureCalls(fetchMock)).toHaveLength(0)
  })

  it('creates a closure with POST and shows the Transport id', async () => {
    const fetchMock = setupFetch()
    render(<RoadClosureDashboard />)
    await openCall()
    fillRequiredFields()

    fireEvent.click(screen.getByRole('button', { name: 'Send to Transport' }))

    expect(await screen.findByText('Sent to Transport as closure #4.')).toBeInTheDocument()
    expect(screen.getByText(/Transport closure #4/)).toBeInTheDocument()

    const [url, init] = closureCalls(fetchMock)[0]
    expect(url).toBe(`/api/security/v1/calls/${call.id}/road-closures`)
    expect(init?.method).toBe('POST')
    expect(init?.credentials).toBe('include')

    const sent = JSON.parse(String(init?.body))
    expect(sent.address).toEqual({
      streetNumber: '16',
      streetName: 'Regina Street South',
      city: 'Waterloo',
      postalCode: 'N2J 4A8',
    })
    expect(sent.routeIds).toBeUndefined()
  })

  it('updates with PUT and resolves with POST /resolve after confirming', async () => {
    const fetchMock = setupFetch()
    render(<RoadClosureDashboard />)
    await openCall()
    fillRequiredFields()

    fireEvent.click(screen.getByRole('button', { name: 'Send to Transport' }))
    await screen.findByText('Sent to Transport as closure #4.')

    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))
    expect(await screen.findByText('Closure #4 updated in Transport.')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Resolve closure' }))
    expect(closureCalls(fetchMock)).toHaveLength(2) // nothing sent until confirmed
    fireEvent.click(screen.getByRole('button', { name: 'Yes, resolve it' }))
    expect(await screen.findByText('Closure #4 resolved in Transport.')).toBeInTheDocument()

    const calls = closureCalls(fetchMock).map(([url, init]) => [init?.method, String(url).split(call.id)[1]])
    expect(calls).toEqual([
      ['POST', '/road-closures'],
      ['PUT', '/road-closures'],
      ['POST', '/road-closures/resolve'],
    ])

    expect(screen.getByRole('button', { name: 'Save changes' })).toBeDisabled()
    expect(screen.getByText(/can no longer be edited/)).toBeInTheDocument()
  })

  it('adopts the existing Transport id when create answers 409', async () => {
    setupFetch(() =>
      response(
        result({ success: false, httpStatusCode: 409, errorMessage: 'exists', transportRoadClosureId: 4 }),
        409
      )
    )
    render(<RoadClosureDashboard />)
    await openCall()
    fillRequiredFields()

    fireEvent.click(screen.getByRole('button', { name: 'Send to Transport' }))

    expect(await screen.findByText(/Transport already has closure #4/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Save changes' })).toBeInTheDocument()
  })

  it('returns to "Send to Transport" when Security has no closure for an update', async () => {
    localStorage.setItem(
      'security.roadClosures.v1',
      JSON.stringify({ [call.id]: { transportId: 9, status: 'active' } })
    )
    setupFetch(() =>
      response(
        result({ success: false, httpStatusCode: 409, errorMessage: 'none', transportRoadClosureId: null }),
        409
      )
    )
    render(<RoadClosureDashboard />)
    await openCall()
    fillRequiredFields()

    fireEvent.click(screen.getByRole('button', { name: 'Save changes' }))

    expect(await screen.findByText(/Security has no Transport closure recorded/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send to Transport' })).toBeInTheDocument()
  })

  it('shows the service reason when Transport cannot be reached', async () => {
    setupFetch(() =>
      response(
        result({
          success: false,
          httpStatusCode: 502,
          errorMessage: 'Could not complete the outbound request.',
          transportRoadClosureId: null,
        }),
        502
      )
    )
    render(<RoadClosureDashboard />)
    await openCall()
    fillRequiredFields()

    fireEvent.click(screen.getByRole('button', { name: 'Send to Transport' }))

    expect(await screen.findByText('Could not complete the outbound request.')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send to Transport' })).toBeEnabled()
  })

  it('explains that only administrators can send closures on 403', async () => {
    setupFetch(() => response({}, 403))
    render(<RoadClosureDashboard />)
    await openCall()
    fillRequiredFields()

    fireEvent.click(screen.getByRole('button', { name: 'Send to Transport' }))

    expect(await screen.findByText(/Only Security Administrators/)).toBeInTheDocument()
  })

  it('keeps a draft when switching between calls', async () => {
    setupFetch()
    render(<RoadClosureDashboard />)
    await openCall()
    fireEvent.change(screen.getByLabelText('Street name'), { target: { value: 'King Street' } })

    fireEvent.click(screen.getByRole('button', { name: /Downtown transit terminal/ })) // reselect
    await waitFor(() => expect(screen.getByLabelText('Street name')).toHaveValue('King Street'))
  })
})
