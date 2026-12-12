import {describe, it, expect, vi, beforeEach, afterEach} from 'vitest'
import { render, screen, fireEvent, waitFor } from '@testing-library/react'
import App from '../App'

const personnel = [
  {
    officerId: 'officer-1',
    userId: null,
    badgeNumber: 'B1001',
    firstName: 'John',
    lastName: 'Stamos',
    rankTitle: 'Constable',
    phone: null,
    email: 'johnStamos@gmail.com',
    hireDate: null,
    isActive: true,
    createdAt: '2026-01-01',
    currentRole: 'Police Officer',
  },
]

const roadClosures = [
  {
    closureId: 'closure-1',
    roadName: 'King Street',
    description: 'Road closed due to construction.',
    location: 'Between Queen Street and Ontario Street',
    startDate: '2026-01-01T10:00:00Z',
    endDate: '2026-01-01T16:00:00Z',
    status: 'Active',
    lastUpdated: '2026-01-01T10:00:00Z',
  },
  {
    closureId: 'closure-2',
    roadName: 'Weber Street',
    description: 'Lane closure due to emergency repairs.',
    location: 'Near Frederick Street',
    startDate: '2026-01-01T11:00:00Z',
    endDate: null,
    status: 'Active',
    lastUpdated: '2026-01-01T11:00:00Z',
  },
]

const authenticatedUser = {
  authenticated: true,
  userId: 'user-1',
  username: 'testadmin',
  roles: ['Security Administrator'],
}

const successfulResponse = (data: unknown): Response => ({
  ok: true,
  status: 200,
  json: async () => data,
  text: async () => '',
}) as Response

function mockAuthenticatedFetch() {
  return vi.fn((input: RequestInfo | URL, _init?: RequestInit) => {
    const url = String(input)

    if (url.includes('/auth/me')) {
      return Promise.resolve(successfulResponse(authenticatedUser))
    }

    if (url.includes('/auth/logout')) {
      return Promise.resolve(successfulResponse({ message: 'Logged out' }))
    }

    if (url.includes('/road-closures')) {
      return Promise.resolve(successfulResponse(roadClosures))
    }

    if (url.endsWith('/personnel')) {
      return Promise.resolve(successfulResponse(personnel))
    }

    return Promise.resolve(successfulResponse({}))
  })
}

describe('Security Admin Dashboard', () => {
  beforeEach(() => {
    vi.stubGlobal('fetch', mockAuthenticatedFetch())
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('renders the dashboard and restores an authenticated session', async () => {
    render(<App />)

    expect(
      screen.getByRole('heading', { name: 'Security Administration' })
    ).toBeInTheDocument()

    expect(await screen.findByText('B1001')).toBeInTheDocument()
    expect(screen.getByText(/Signed in as/)).toBeInTheDocument()
  })

  it('displays personnel returned by the API', async () => {
    render(<App />)

    expect(await screen.findByText('John Stamos')).toBeInTheDocument()
    expect(
      screen.getByRole('cell', { name: 'Police Officer' })
    ).toBeInTheDocument()
  })

  it('displays an error when personnel cannot be loaded', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)

        if (url.includes('/auth/me')) {
          return Promise.resolve(successfulResponse(authenticatedUser))
        }

        if (url.includes('/road-closures')) {
          return Promise.resolve(successfulResponse(roadClosures))
        }

        if (url.endsWith('/personnel')) {
          return Promise.resolve({
            ok: false,
            status: 500,
            json: async () => ({}),
            text: async () => 'Personnel service failed',
          } as Response)
        }

        return Promise.resolve(successfulResponse({}))
      })
    )

    render(<App />)

    expect(
      await screen.findByText(/Failed to load personnel|Personnel service failed/)
    ).toBeInTheDocument()
  })

  it('displays the login form when no session exists', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        if (String(input).includes('/auth/me')) {
          return Promise.resolve({
            ok: false,
            status: 401,
            json: async () => ({ authenticated: false }),
            text: async () => '',
          } as Response)
        }

        return Promise.resolve(successfulResponse({}))
      })
    )

    render(<App />)

    expect(await screen.findByLabelText('Username')).toBeInTheDocument()
    expect(screen.getByLabelText('Password')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeInTheDocument()
  })

  it('signs in through the Security authentication endpoint', async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL, _init?: RequestInit) => {
      const url = String(input)

      if (url.includes('/auth/me')) {
        return Promise.resolve({
          ok: false,
          status: 401,
          json: async () => ({ authenticated: false }),
          text: async () => '',
        } as Response)
      }

      if (url.includes('/auth/login')) {
        return Promise.resolve(successfulResponse({
          authenticated: true,
          username: 'testadmin',
          roles: ['Security Administrator'],
        }))
      }

      if (url.includes('/road-closures')) {
        return Promise.resolve(successfulResponse(roadClosures))
      }

      if (url.endsWith('/personnel')) {
        return Promise.resolve(successfulResponse(personnel))
      }

      return Promise.resolve(successfulResponse({}))
    })

    vi.stubGlobal('fetch', fetchMock)

    render(<App />)

    fireEvent.change(await screen.findByLabelText('Username'), {
      target: { value: 'testadmin' },
    })
    fireEvent.change(screen.getByLabelText('Password'), {
      target: { value: 'password123' },
    })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('B1001')).toBeInTheDocument()

    const loginRequest = fetchMock.mock.calls.find(([url]) =>
      String(url).includes('/auth/login')
    )

    expect(loginRequest?.[1]).toEqual(expect.objectContaining({
      method: 'POST',
      credentials: 'include',
      body: JSON.stringify({
        username: 'testadmin',
        password: 'password123',
        rememberMe: false,
      }),
    }))
  })

  it('logs out through the Security authentication endpoint', async () => {
    const fetchMock = vi.mocked(fetch)
    render(<App />)

    await screen.findByText('B1001')
    fireEvent.click(screen.getByRole('button', { name: 'Sign out' }))

    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledWith(
        '/api/security/v1/auth/logout',
        expect.objectContaining({
          method: 'POST',
          credentials: 'include',
        })
      )
    })

    expect(await screen.findByText('Sign in to Security')).toBeInTheDocument()
  })

  it('displays road closures returned by the API', async () => {
    render(<App />)

    expect(await screen.findByText('King Street')).toBeInTheDocument()
    expect(await screen.findByText('Weber Street')).toBeInTheDocument()
  })

  it('displays an error when road closures cannot be loaded', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn((input: RequestInfo | URL) => {
        const url = String(input)

        if (url.includes('/auth/me')) {
          return Promise.resolve(successfulResponse(authenticatedUser))
        }

        if (url.includes('/road-closures')) {
          return Promise.resolve({
            ok: false,
            status: 500,
            json: async () => ({}),
            text: async () => '',
          } as Response)
        }

        if (url.endsWith('/personnel')) {
          return Promise.resolve(successfulResponse(personnel))
        }

        return Promise.resolve(successfulResponse({}))
      })
    )

    render(<App />)

    expect(
      await screen.findByText(/Failed to load road closures/i)
    ).toBeInTheDocument()
  })

  it('requests road closures again when refresh is clicked', async () => {
    render(<App />)

    await screen.findByText('King Street')

    const initialRequests = vi.mocked(fetch).mock.calls.filter(
      ([url]) => String(url).includes('/road-closures')
    ).length

    fireEvent.click(screen.getByRole('button', { name: /Refresh Closures/i }))

    await waitFor(() => {
      const updatedRequests = vi.mocked(fetch).mock.calls.filter(
        ([url]) => String(url).includes('/road-closures')
      ).length

      expect(updatedRequests).toBeGreaterThan(initialRequests)
    })
  })
})
