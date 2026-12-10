export interface RoadClosureFormState {
  streetNumber: string
  streetName: string
  postalCode: string
  title: string
  description: string
  affectedArea: string
  startTime: string // datetime-local value
  endTime: string
  latitude: string
  longitude: string
  radiusMeters: string
  affectedSegments: string // one per line
  routeIds: string // comma separated
  stopIds: string
  tripIds: string
  vehicleIds: string
}

export type RoadClosureFormErrors = Partial<Record<keyof RoadClosureFormState, string>>

/** Body of the create, update and resolve operations (camelCase, as ASP.NET binds it). */
export interface RoadClosureRequest {
  address: {
    streetNumber: string
    streetName: string
    city: string
    postalCode: string
  }
  title: string
  description: string
  affectedArea?: string
  affectedSegments?: string[]
  startTime?: string
  endTime?: string
  latitude?: number
  longitude?: number
  radiusMeters?: number
  routeIds?: number[]
  stopIds?: number[]
  tripIds?: number[]
  vehicleIds?: number[]
}

export const emptyRoadClosureForm: RoadClosureFormState = {
  streetNumber: '',
  streetName: '',
  postalCode: '',
  title: '',
  description: '',
  affectedArea: '',
  startTime: '',
  endTime: '',
  latitude: '',
  longitude: '',
  radiusMeters: '',
  affectedSegments: '',
  routeIds: '',
  stopIds: '',
  tripIds: '',
  vehicleIds: '',
}

const postalCodePattern = /^[A-Za-z]\d[A-Za-z][ -]?\d[A-Za-z]\d$/

function parseIds(value: string): { ids: number[] | undefined; invalid: boolean } {
  const parts = value.split(/[,\s]+/).filter(Boolean)
  if (parts.length === 0) return { ids: undefined, invalid: false }

  const ids = parts.map(Number)
  const invalid = ids.some(id => !Number.isInteger(id) || id <= 0)
  return { ids: invalid ? undefined : ids, invalid }
}

/** Applies the same rules as the Security service so mistakes show before the request. */
export function validateRoadClosureForm(form: RoadClosureFormState): RoadClosureFormErrors {
  const errors: RoadClosureFormErrors = {}

  if (!form.streetNumber.trim()) errors.streetNumber = 'Enter the street number.'
  else if (form.streetNumber.trim().length > 10) errors.streetNumber = 'Use 10 characters or fewer.'

  if (!form.streetName.trim()) errors.streetName = 'Enter the street name.'
  else if (form.streetName.trim().length > 100) errors.streetName = 'Use 100 characters or fewer.'

  if (!postalCodePattern.test(form.postalCode.trim())) {
    errors.postalCode = 'Use a Canadian postal code, like N2J 2X3.'
  }

  if (!form.title.trim()) errors.title = 'Enter a title.'
  else if (form.title.length > 200) errors.title = 'Use 200 characters or fewer.'

  if (!form.description.trim()) errors.description = 'Describe the closure.'
  else if (form.description.length > 2000) errors.description = 'Use 2,000 characters or fewer.'

  if (form.affectedArea.length > 500) errors.affectedArea = 'Use 500 characters or fewer.'

  const hasLatitude = form.latitude.trim() !== ''
  const hasLongitude = form.longitude.trim() !== ''
  if (hasLatitude !== hasLongitude) {
    const message = 'Enter both latitude and longitude, or leave both empty.'
    errors.latitude = message
    errors.longitude = message
  } else if (hasLatitude) {
    const latitude = Number(form.latitude)
    const longitude = Number(form.longitude)
    if (!(latitude >= -90 && latitude <= 90)) errors.latitude = 'Latitude must be between -90 and 90.'
    if (!(longitude >= -180 && longitude <= 180)) errors.longitude = 'Longitude must be between -180 and 180.'
  }

  if (form.radiusMeters.trim() !== '') {
    const radius = Number(form.radiusMeters)
    if (!Number.isInteger(radius) || radius < 1 || radius > 100000) {
      errors.radiusMeters = 'Use a whole number from 1 to 100,000.'
    }
  }

  if (form.startTime && form.endTime && new Date(form.endTime) <= new Date(form.startTime)) {
    errors.endTime = 'End time must be after the start time.'
  }

  for (const key of ['routeIds', 'stopIds', 'tripIds', 'vehicleIds'] as const) {
    if (parseIds(form[key]).invalid) errors[key] = 'Enter whole numbers separated by commas.'
  }

  return errors
}

const toIso = (local: string) => (local ? new Date(local).toISOString() : undefined)

/** Converts a validated form into the request body. Empty optional fields are left out. */
export function toRoadClosureRequest(form: RoadClosureFormState): RoadClosureRequest {
  const segments = form.affectedSegments.split('\n').map(s => s.trim()).filter(Boolean)
  const hasCoordinates = form.latitude.trim() !== '' && form.longitude.trim() !== ''

  return {
    address: {
      streetNumber: form.streetNumber.trim(),
      streetName: form.streetName.trim(),
      city: 'Waterloo',
      postalCode: form.postalCode.trim().toUpperCase(),
    },
    title: form.title.trim(),
    description: form.description.trim(),
    affectedArea: form.affectedArea.trim() || undefined,
    affectedSegments: segments.length ? segments : undefined,
    startTime: toIso(form.startTime),
    endTime: toIso(form.endTime),
    latitude: hasCoordinates ? Number(form.latitude) : undefined,
    longitude: hasCoordinates ? Number(form.longitude) : undefined,
    radiusMeters: form.radiusMeters.trim() ? Number(form.radiusMeters) : undefined,
    routeIds: parseIds(form.routeIds).ids,
    stopIds: parseIds(form.stopIds).ids,
    tripIds: parseIds(form.tripIds).ids,
    vehicleIds: parseIds(form.vehicleIds).ids,
  }
}
