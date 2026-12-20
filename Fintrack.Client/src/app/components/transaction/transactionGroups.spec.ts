import { describe, expect, it } from 'vitest'
import { groupTransactionsByDay } from './transactionGroups'
import type { TransactionDto } from '@/services/transactionService'

const transaction = (id: string, date: string, amount: number): TransactionDto => ({
  id,
  description: id,
  categoryName: 'General',
  categoryIcon: null,
  categoryColor: null,
  date,
  amount,
  type: amount >= 0 ? 'Income' : 'Expense',
})

const now = new Date(2026, 11, 20, 15, 0, 0)

describe('groupTransactionsByDay', () => {
  it('returns no groups when there are no transactions', () => {
    expect(groupTransactionsByDay([], now, 'es-CR')).toEqual([])
  })

  it('orders days from the most recent, whatever order they arrive in', () => {
    const groups = groupTransactionsByDay(
      [
        transaction('a', '2026-12-05T00:00:00Z', -10),
        transaction('b', '2026-12-18T00:00:00Z', -20),
        transaction('c', '2026-12-11T00:00:00Z', -30),
      ],
      now,
      'es-CR',
    )

    expect(groups.map(group => group.key)).toEqual(['2026-12-18', '2026-12-11', '2026-12-05'])
  })

  it('labels today and yesterday, and writes other days in full', () => {
    const groups = groupTransactionsByDay(
      [
        transaction('today', '2026-12-20T00:00:00Z', -10),
        transaction('yesterday', '2026-12-19T00:00:00Z', -20),
        transaction('older', '2026-12-01T00:00:00Z', -30),
      ],
      now,
      'es-CR',
    )

    expect(groups[0]!.date).toBe('Hoy')
    expect(groups[1]!.date).toBe('Ayer')
    expect(groups[2]!.date).toMatch(/^Martes,? 1 de diciembre$/)
  })

  it('totals each day as incomes minus expenses', () => {
    const groups = groupTransactionsByDay(
      [
        transaction('salary', '2026-12-15T00:00:00Z', 1000),
        transaction('market', '2026-12-15T00:00:00Z', -250),
        transaction('fuel', '2026-12-15T00:00:00Z', -150),
        transaction('lunch', '2026-12-14T00:00:00Z', -40),
      ],
      now,
      'es-CR',
    )

    expect(groups.map(group => group.total)).toEqual([600, -40])
  })

  it('puts the latest transaction of a day first', () => {
    const groups = groupTransactionsByDay(
      [
        transaction('morning', '2026-12-15T08:00:00Z', -10),
        transaction('evening', '2026-12-15T19:30:00Z', -20),
        transaction('noon', '2026-12-15T12:00:00Z', -30),
      ],
      now,
      'es-CR',
    )

    expect(groups[0]!.items.map(item => item.id)).toEqual(['evening', 'noon', 'morning'])
  })

  it('keeps the incoming order for transactions without a time of day', () => {
    const groups = groupTransactionsByDay(
      [
        transaction('registered-last', '2026-12-15T00:00:00Z', -10),
        transaction('registered-second', '2026-12-15T00:00:00Z', -20),
        transaction('registered-first', '2026-12-15T00:00:00Z', -30),
      ],
      now,
      'es-CR',
    )

    expect(groups[0]!.items.map(item => item.id)).toEqual([
      'registered-last',
      'registered-second',
      'registered-first',
    ])
  })

  it('keeps a late-evening transaction on its own calendar day', () => {
    const groups = groupTransactionsByDay([transaction('late', '2026-12-10T23:30:00Z', -10)], now, 'es-CR')

    expect(groups).toHaveLength(1)
    expect(groups[0]!.key).toBe('2026-12-10')
  })
})
