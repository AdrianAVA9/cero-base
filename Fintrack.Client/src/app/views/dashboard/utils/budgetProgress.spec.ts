import { describe, it, expect } from 'vitest'
import type { BudgetSummaryDto } from '@/services/dashboardService'
import { describeBudget, describeBudgetPace, getBudgetPace, getBudgetStatus } from './budgetProgress'
import { formatDashboardCurrency } from './dashboardFormatters'
import { getDashboardPeriod } from './dashboardPeriod'

const dec20 = new Date(2026, 11, 20, 15, 30, 0)
const currentMonth = getDashboardPeriod(12, 2026, dec20)
const pastMonth = getDashboardPeriod(11, 2026, dec20)

const budget = (spentAmount: number, totalBudget: number): BudgetSummaryDto => ({
  id: `budget-${spentAmount}-${totalBudget}`,
  categoryName: 'Categoría',
  totalBudget,
  spentAmount,
  remainingAmount: totalBudget - spentAmount,
  percentage: totalBudget > 0 ? (spentAmount / totalBudget) * 100 : 0,
  icon: null,
  color: null,
})

describe('getBudgetStatus', () => {
  it.each([
    [0, 100, 'ok'],
    [79, 100, 'ok'],
    [80, 100, 'near'],
    [99, 100, 'near'],
    [100, 100, 'full'],
    [101, 100, 'over'],
    [0, 0, 'ok'],
    [5, 0, 'over'],
  ])('spent %d of %d is %s', (spent, total, expected) => {
    expect(getBudgetStatus(spent, total)).toBe(expected)
  })
})

describe('describeBudget', () => {
  it('says what is left, how close the limit is, or by how much it was exceeded', () => {
    expect(describeBudget(budget(60, 100))).toBe(`Quedan ${formatDashboardCurrency(40)}`)
    expect(describeBudget(budget(91, 100))).toBe(`Cerca del límite: quedan ${formatDashboardCurrency(9)}`)
    expect(describeBudget(budget(100, 100))).toBe('Usado por completo')
    expect(describeBudget(budget(110, 100))).toBe(`Excedido por ${formatDashboardCurrency(10)}`)
  })
})

describe('getBudgetPace', () => {
  it('flags spending ahead of the month and works out the daily allowance', () => {
    const pace = getBudgetPace([budget(742_400, 900_000)], currentMonth)

    expect(pace.status).toBe('ahead')
    expect(pace.remaining).toBe(157_600)
    expect(pace.percentage).toBeCloseTo(82.49, 1)
    expect(pace.paceDifference).toBeCloseTo(742_400 - 900_000 * (20 / 31))
    expect(pace.dailyAllowance).toBeCloseTo(157_600 / 11)
  })

  it('is on track when spending follows the days gone by', () => {
    const pace = getBudgetPace([budget(300_000, 500_000), budget(200_000, 400_000)], currentMonth)

    expect(pace.totalBudget).toBe(900_000)
    expect(pace.totalSpent).toBe(500_000)
    expect(pace.status).toBe('onTrack')
  })

  it('is over once the total is exceeded, with no daily allowance', () => {
    const pace = getBudgetPace([budget(950_000, 900_000)], currentMonth)

    expect(pace.status).toBe('over')
    expect(pace.dailyAllowance).toBeNull()
  })

  it('never reports a past month as ahead', () => {
    const pace = getBudgetPace([budget(880_000, 900_000)], pastMonth)

    expect(pace.status).toBe('onTrack')
    expect(pace.dailyAllowance).toBeNull()
  })

  it('handles a month without budgets', () => {
    expect(getBudgetPace([], currentMonth)).toMatchObject({ totalBudget: 0, percentage: 0, status: 'onTrack' })
  })
})

describe('describeBudgetPace', () => {
  it('warns when ahead of pace and gives the amount per day', () => {
    const pace = getBudgetPace([budget(742_400, 900_000)], currentMonth)
    const summary = describeBudgetPace(pace, currentMonth)

    expect(summary.label).toBe('Vas adelantado')
    expect(summary.tone).toBe('warning')
    expect(summary.message).toContain('más de lo esperado para el día 20')
    expect(summary.message).toContain(formatDashboardCurrency(157_600))
    expect(summary.message).toContain(`${formatDashboardCurrency(157_600 / 11)} por día`)
  })

  it('reassures when below the expected pace', () => {
    const pace = getBudgetPace([budget(300_000, 900_000)], currentMonth)
    const summary = describeBudgetPace(pace, currentMonth)

    expect(summary.label).toBe('Vas al día')
    expect(summary.tone).toBe('good')
    expect(summary.message).toContain('por debajo de lo esperado para el día 20')
  })

  it('reports the overspend when the total is exceeded', () => {
    const pace = getBudgetPace([budget(950_000, 900_000)], currentMonth)
    const summary = describeBudgetPace(pace, currentMonth)

    expect(summary.label).toBe('Excedido')
    expect(summary.tone).toBe('danger')
    expect(summary.message).toContain(formatDashboardCurrency(50_000))
  })

  it('summarises a closed month without pace or daily figures', () => {
    const summary = describeBudgetPace(getBudgetPace([budget(880_000, 900_000)], pastMonth), pastMonth)

    expect(summary.label).toBe('Dentro del presupuesto')
    expect(summary.message).toBe(`Cerraste el mes con ${formatDashboardCurrency(20_000)} sin gastar.`)
  })

  it('says a future month has not started', () => {
    const future = getDashboardPeriod(1, 2027, dec20)
    const summary = describeBudgetPace(getBudgetPace([budget(0, 900_000)], future), future)

    expect(summary.tone).toBe('neutral')
    expect(summary.message).toBe('Enero aún no empieza.')
  })
})
