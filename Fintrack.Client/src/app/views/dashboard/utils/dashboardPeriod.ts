export const MONTH_NAMES = [
  'enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio',
  'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre',
] as const

export const MONTH_SHORT_NAMES = [
  'ene', 'feb', 'mar', 'abr', 'may', 'jun',
  'jul', 'ago', 'sep', 'oct', 'nov', 'dic',
] as const

/** Where the month shown on the dashboard sits relative to today. */
export interface DashboardPeriod {
  month: number
  year: number
  isCurrent: boolean
  isPast: boolean
  isFuture: boolean
  /** Today's day for the current month, the last day for a past month, 0 for a future one. */
  dayOfMonth: number
  daysInMonth: number
  /** Days after today until the month ends. 0 outside the current month. */
  daysLeft: number
  /** Share of the month already gone, from 0 to 1. */
  elapsedRatio: number
}

export const getDashboardPeriod = (month: number, year: number, now: Date = new Date()): DashboardPeriod => {
  const daysInMonth = new Date(year, month, 0).getDate()
  const selected = year * 12 + month
  const today = now.getFullYear() * 12 + now.getMonth() + 1
  const isCurrent = selected === today
  const isPast = selected < today
  const dayOfMonth = isCurrent ? now.getDate() : isPast ? daysInMonth : 0

  return {
    month,
    year,
    isCurrent,
    isPast,
    isFuture: selected > today,
    dayOfMonth,
    daysInMonth,
    daysLeft: isCurrent ? daysInMonth - dayOfMonth : 0,
    elapsedRatio: dayOfMonth / daysInMonth,
  }
}

export const monthName = (month: number): string => MONTH_NAMES[month - 1] ?? ''

/** Short name of the month before the given one, e.g. 1 → "dic". */
export const previousMonthShortName = (month: number): string => MONTH_SHORT_NAMES[(month + 10) % 12] ?? ''

const pad = (value: number): string => value.toString().padStart(2, '0')

const localIsoWithOffset = (date: Date): string => {
  const offset = -date.getTimezoneOffset()
  const sign = offset >= 0 ? '+' : '-'
  const absOffset = Math.abs(offset)

  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
    + `T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`
    + `${sign}${pad(Math.floor(absOffset / 60))}:${pad(absOffset % 60)}`
}

/**
 * Reference date the API uses to pick the month. For the current month it is the user's
 * local time, so "this month" follows their clock and not the server's.
 */
export const getReferenceDate = (month: number, year: number, now: Date = new Date()): string =>
  getDashboardPeriod(month, year, now).isCurrent
    ? localIsoWithOffset(now)
    : `${year}-${pad(month)}-01T12:00:00Z`
