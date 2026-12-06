// The Security service has no "get the closure for this call" endpoint yet, so the dashboard
// remembers what each operation returned. If this memory is lost, pressing "Send to Transport"
// answers 409 with the existing Transport id and the dashboard adopts it again.

export type KnownClosureStatus = 'active' | 'resolved' | 'unknown'

export interface KnownClosure {
  transportId: number
  status: KnownClosureStatus
}

const STORAGE_KEY = 'security.roadClosures.v1'

function readAll(): Record<string, KnownClosure> {
  try {
    return JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '{}') as Record<string, KnownClosure>
  } catch {
    return {}
  }
}

function writeAll(value: Record<string, KnownClosure>) {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(value))
  } catch {
    // Storage can be blocked; the dashboard still works for this page load.
  }
}

export function getKnownClosure(callId: string): KnownClosure | undefined {
  return readAll()[callId]
}

export function setKnownClosure(callId: string, closure: KnownClosure) {
  writeAll({ ...readAll(), [callId]: closure })
}

export function clearKnownClosure(callId: string) {
  const all = readAll()
  delete all[callId]
  writeAll(all)
}
