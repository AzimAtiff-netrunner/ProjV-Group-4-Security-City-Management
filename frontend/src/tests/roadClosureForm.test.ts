import { describe, expect, it } from 'vitest'
import {
  emptyRoadClosureForm,
  toRoadClosureRequest,
  validateRoadClosureForm,
  type RoadClosureFormState,
} from '../roadClosureForm'

const valid: RoadClosureFormState = {
  ...emptyRoadClosureForm,
  streetNumber: '100',
  streetName: 'King Street North',
  postalCode: 'n2j 2x3',
  title: 'Road closure',
  description: 'Lane blocked',
}

describe('validateRoadClosureForm', () => {
  it('accepts a minimal valid form', () => {
    expect(validateRoadClosureForm(valid)).toEqual({})
  })

  it('requires the mandatory fields and a Canadian postal code', () => {
    const errors = validateRoadClosureForm(emptyRoadClosureForm)
    expect(Object.keys(errors)).toEqual(
      expect.arrayContaining(['streetNumber', 'streetName', 'postalCode', 'title', 'description'])
    )
    expect(validateRoadClosureForm({ ...valid, postalCode: '12345' }).postalCode).toBeDefined()
  })

  it('requires latitude and longitude together and within range', () => {
    expect(validateRoadClosureForm({ ...valid, latitude: '43.4' }).longitude).toBeDefined()
    expect(validateRoadClosureForm({ ...valid, latitude: '91', longitude: '0' }).latitude).toBeDefined()
    expect(validateRoadClosureForm({ ...valid, latitude: '43.4', longitude: '-80.5' })).toEqual({})
  })

  it('rejects an end time that is not after the start time', () => {
    const errors = validateRoadClosureForm({
      ...valid,
      startTime: '2026-12-06T10:00',
      endTime: '2026-12-06T09:00',
    })
    expect(errors.endTime).toBeDefined()
  })

  it('rejects ids that are not positive whole numbers', () => {
    expect(validateRoadClosureForm({ ...valid, routeIds: '1, 0' }).routeIds).toBeDefined()
    expect(validateRoadClosureForm({ ...valid, tripIds: '1.5' }).tripIds).toBeDefined()
  })
})

describe('toRoadClosureRequest', () => {
  it('omits empty optional fields, upper-cases the postal code and fixes the city', () => {
    const request = toRoadClosureRequest(valid)
    expect(request.address).toEqual({
      streetNumber: '100',
      streetName: 'King Street North',
      city: 'Waterloo',
      postalCode: 'N2J 2X3',
    })
    expect(request.affectedArea).toBeUndefined()
    expect(request.routeIds).toBeUndefined()
    expect(request.latitude).toBeUndefined()
  })

  it('parses ids, segments, coordinates and ISO times', () => {
    const request = toRoadClosureRequest({
      ...valid,
      routeIds: '12, 14',
      affectedSegments: 'King St\n\nErb St',
      latitude: '43.46',
      longitude: '-80.52',
      radiusMeters: '250',
      startTime: '2026-12-06T10:00',
    })
    expect(request.routeIds).toEqual([12, 14])
    expect(request.affectedSegments).toEqual(['King St', 'Erb St'])
    expect(request.latitude).toBe(43.46)
    expect(request.radiusMeters).toBe(250)
    expect(request.startTime).toMatch(/^2026-12-06T\d\d:00:00\.000Z$/)
  })
})
