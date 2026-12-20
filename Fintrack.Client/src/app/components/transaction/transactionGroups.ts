import { parseCalendarDateFromApi } from '@/app/utils/calendarDate'
import type { TransactionDto } from '@/services/transactionService'

export interface TransactionGroup {
  /** Calendar day as YYYY-MM-DD: stable and sortable. */
  key: string
  /** Heading shown for the day: "Hoy", "Ayer" or the full date. */
  date: string
  /** Net of the day: incomes add, expenses subtract. */
  total: number
  items: TransactionDto[]
}

const pad = (value: number): string => value.toString().padStart(2, '0')

const dayKey = (date: Date): string => `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`

const timestamp = (isoDate: string): number => {
  const time = new Date(isoDate).getTime()
  return Number.isFinite(time) ? time : 0
}

/**
 * Groups transactions by calendar day, newest day first and newest transaction first inside each day.
 * Transactions that share the same moment keep the order they arrived in, which the API already
 * sorts by when they were registered.
 */
export const groupTransactionsByDay = (
  transactions: TransactionDto[],
  now: Date = new Date(),
  locale: string = navigator.language || 'es-ES',
): TransactionGroup[] => {
  const todayKey = dayKey(now)
  const yesterday = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1)
  const yesterdayKey = dayKey(yesterday)

  const groups = new Map<string, TransactionGroup>()

  for (const transaction of transactions) {
    const day = parseCalendarDateFromApi(transaction.date)
    const key = dayKey(day)

    let group = groups.get(key)
    if (!group) {
      let label: string
      if (key === todayKey) {
        label = 'Hoy'
      } else if (key === yesterdayKey) {
        label = 'Ayer'
      } else {
        const formatted = day.toLocaleDateString(locale, { weekday: 'long', day: 'numeric', month: 'long' })
        label = formatted.charAt(0).toUpperCase() + formatted.slice(1)
      }
      group = { key, date: label, total: 0, items: [] }
      groups.set(key, group)
    }

    group.items.push(transaction)
    group.total += transaction.amount
  }

  return [...groups.values()]
    .sort((a, b) => b.key.localeCompare(a.key))
    .map(group => ({
      ...group,
      // Array.prototype.sort is stable, so equal timestamps keep their incoming order.
      items: [...group.items].sort((a, b) => timestamp(b.date) - timestamp(a.date)),
    }))
}
