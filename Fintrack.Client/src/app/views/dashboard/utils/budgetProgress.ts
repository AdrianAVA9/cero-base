import type { BudgetSummaryDto } from '@/services/dashboardService'
import type { DashboardPeriod } from './dashboardPeriod'
import { monthName } from './dashboardPeriod'
import { formatDashboardCurrency } from './dashboardFormatters'

/** Budgets at or above this share of their limit are flagged as close to it. */
const NEAR_LIMIT_RATIO = 0.8

/** Spending this far above the expected pace (as a share of the total budget) counts as ahead. */
const PACE_TOLERANCE_RATIO = 0.05

export type BudgetStatus = 'ok' | 'near' | 'full' | 'over'
export type Tone = 'good' | 'warning' | 'danger' | 'neutral'

/**
 * State of one budget. Exactly 100% is its own neutral state: a fixed expense paid
 * in full (rent, a subscription) is not a warning.
 */
export const getBudgetStatus = (spent: number, total: number): BudgetStatus => {
  if (spent > total) return 'over'
  if (total <= 0) return 'ok'
  if (spent === total) return 'full'
  return spent / total >= NEAR_LIMIT_RATIO ? 'near' : 'ok'
}

export const budgetStatusTone: Record<BudgetStatus, Tone> = {
  ok: 'good',
  near: 'warning',
  full: 'neutral',
  over: 'danger',
}

export const describeBudget = (budget: BudgetSummaryDto): string => {
  const remaining = formatDashboardCurrency(Math.abs(budget.remainingAmount))

  switch (getBudgetStatus(budget.spentAmount, budget.totalBudget)) {
    case 'over':
      return `Excedido por ${remaining}`
    case 'full':
      return 'Usado por completo'
    case 'near':
      return `Cerca del límite: quedan ${remaining}`
    default:
      return `Quedan ${remaining}`
  }
}

export type PaceStatus = 'onTrack' | 'ahead' | 'over'

export interface BudgetPace {
  totalBudget: number
  totalSpent: number
  remaining: number
  /** Share of the total budget already spent, 0 to 100 and beyond. */
  percentage: number
  /** How far above (positive) or below (negative) the expected spending for today. */
  paceDifference: number
  /** What can be spent per remaining day. Null outside the current month or once over budget. */
  dailyAllowance: number | null
  status: PaceStatus
}

export const getBudgetPace = (budgets: BudgetSummaryDto[], period: DashboardPeriod): BudgetPace => {
  const totalBudget = budgets.reduce((sum, b) => sum + b.totalBudget, 0)
  const totalSpent = budgets.reduce((sum, b) => sum + b.spentAmount, 0)
  const remaining = totalBudget - totalSpent
  const paceDifference = totalSpent - totalBudget * period.elapsedRatio

  let status: PaceStatus = 'onTrack'
  if (remaining < 0) {
    status = 'over'
  } else if (period.isCurrent && paceDifference > totalBudget * PACE_TOLERANCE_RATIO) {
    status = 'ahead'
  }

  return {
    totalBudget,
    totalSpent,
    remaining,
    percentage: totalBudget > 0 ? (totalSpent / totalBudget) * 100 : 0,
    paceDifference,
    dailyAllowance: period.isCurrent && remaining >= 0 ? remaining / Math.max(period.daysLeft, 1) : null,
    status,
  }
}

export interface BudgetPaceSummary {
  label: string
  tone: Tone
  message: string
}

const remainingSentence = (pace: BudgetPace, period: DashboardPeriod): string => {
  const remaining = formatDashboardCurrency(pace.remaining)
  if (period.daysLeft === 0 || pace.dailyAllowance === null) {
    return `Te quedan ${remaining} para cerrar el mes.`
  }
  return `Te quedan ${remaining}: unos ${formatDashboardCurrency(pace.dailyAllowance)} por día hasta fin de mes.`
}

/** The widget's headline: a short status label and a sentence the user can act on. */
export const describeBudgetPace = (pace: BudgetPace, period: DashboardPeriod): BudgetPaceSummary => {
  const overBy = formatDashboardCurrency(Math.abs(pace.remaining))

  if (period.isFuture) {
    return {
      label: 'Sin empezar',
      tone: 'neutral',
      message: `${monthName(period.month)} aún no empieza.`.replace(/^./, c => c.toUpperCase()),
    }
  }

  if (period.isPast) {
    return pace.status === 'over'
      ? { label: 'Excedido', tone: 'danger', message: `Cerraste el mes ${overBy} por encima del presupuesto.` }
      : {
          label: 'Dentro del presupuesto',
          tone: 'good',
          message: `Cerraste el mes con ${formatDashboardCurrency(pace.remaining)} sin gastar.`,
        }
  }

  if (pace.status === 'over') {
    return { label: 'Excedido', tone: 'danger', message: `Te pasaste del presupuesto del mes por ${overBy}.` }
  }

  const difference = formatDashboardCurrency(Math.abs(pace.paceDifference))
  const day = period.dayOfMonth

  if (pace.status === 'ahead') {
    return {
      label: 'Vas adelantado',
      tone: 'warning',
      message: `Has gastado ${difference} más de lo esperado para el día ${day}. ${remainingSentence(pace, period)}`,
    }
  }

  const paceSentence = pace.paceDifference > 0
    ? `Vas al ritmo esperado para el día ${day}.`
    : `Vas ${difference} por debajo de lo esperado para el día ${day}.`

  return { label: 'Vas al día', tone: 'good', message: `${paceSentence} ${remainingSentence(pace, period)}` }
}
