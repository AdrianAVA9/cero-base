import { describe, it, expect } from 'vitest'
import { getDashboardPeriod, getReferenceDate, previousMonthShortName } from './dashboardPeriod'

const dec20 = new Date(2026, 11, 20, 15, 30, 0)

describe('getDashboardPeriod', () => {
  it('describes the current month from today', () => {
    const period = getDashboardPeriod(12, 2026, dec20)

    expect(period).toMatchObject({
      isCurrent: true,
      isPast: false,
      isFuture: false,
      dayOfMonth: 20,
      daysInMonth: 31,
      daysLeft: 11,
    })
    expect(period.elapsedRatio).toBeCloseTo(20 / 31)
  })

  it('treats a past month as fully elapsed', () => {
    const period = getDashboardPeriod(2, 2026, dec20)

    expect(period).toMatchObject({
      isCurrent: false,
      isPast: true,
      dayOfMonth: 28,
      daysInMonth: 28,
      daysLeft: 0,
      elapsedRatio: 1,
    })
  })

  it('treats a future month as not started, across the year boundary', () => {
    const period = getDashboardPeriod(1, 2027, dec20)

    expect(period).toMatchObject({ isCurrent: false, isPast: false, isFuture: true, dayOfMonth: 0, elapsedRatio: 0 })
  })

  it('counts 29 days for February in a leap year', () => {
    expect(getDashboardPeriod(2, 2024, dec20).daysInMonth).toBe(29)
  })
})

describe('previousMonthShortName', () => {
  it('wraps January back to December', () => {
    expect(previousMonthShortName(1)).toBe('dic')
    expect(previousMonthShortName(12)).toBe('nov')
  })
})

describe('getReferenceDate', () => {
  it('sends the local time with its offset for the current month', () => {
    expect(getReferenceDate(12, 2026, dec20)).toMatch(/^2026-12-20T15:30:00[+-]\d{2}:\d{2}$/)
  })

  it('sends a fixed date inside the month for any other month', () => {
    expect(getReferenceDate(3, 2026, dec20)).toBe('2026-03-01T12:00:00Z')
  })
})
