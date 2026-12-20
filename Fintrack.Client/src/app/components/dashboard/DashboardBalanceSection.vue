<script setup lang="ts">
import { computed } from 'vue'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import { formatDashboardCurrency } from '@/app/views/dashboard/utils/dashboardFormatters'
import {
  monthName,
  previousMonthShortName,
  type DashboardPeriod,
} from '@/app/views/dashboard/utils/dashboardPeriod'

const props = defineProps<{
  totalBalance: number
  monthlyIncome: number
  monthlyExpenses: number
  /** Change against the previous month, in percent. Null when there is nothing to compare with. */
  incomeChange: number | null
  expenseChange: number | null
  period: DashboardPeriod
}>()

interface ChangeSummary {
  label: string
  icon: string
  colorClass: string
}

const totalBalanceClass = computed(() =>
  props.totalBalance < 0 ? 'text-cero-danger' : 'text-[#F3F4F6]',
)

const hasMovements = computed(() => props.monthlyIncome !== 0 || props.monthlyExpenses !== 0)

const subtitle = computed(() => {
  const name = monthName(props.period.month)

  if (props.period.isFuture) {
    return `${name.charAt(0).toUpperCase()}${name.slice(1)} aún no empieza.`
  }
  if (!hasMovements.value) {
    return props.period.isPast ? `No hubo movimientos en ${name}.` : `Aún no hay movimientos en ${name}.`
  }
  return props.period.isPast
    ? 'Ingresos menos gastos. Mes cerrado.'
    : `Ingresos menos gastos. Día ${props.period.dayOfMonth} de ${props.period.daysInMonth}.`
})

/** Going up is good news for income and bad news for expenses. */
const summariseChange = (change: number | null, upIsGood: boolean): ChangeSummary | null => {
  if (change === null) return null

  const previous = previousMonthShortName(props.period.month)
  const rounded = Math.round(Math.abs(change))
  if (rounded === 0) {
    return { label: `Igual que en ${previous}`, icon: 'trending_flat', colorClass: 'text-on-surface-variant' }
  }

  const isUp = change > 0
  return {
    label: `${rounded}% ${isUp ? 'más' : 'menos'} que en ${previous}`,
    icon: isUp ? 'trending_up' : 'trending_down',
    colorClass: isUp === upIsGood ? 'text-primary-container' : 'text-amber-400',
  }
}

const incomeChangeSummary = computed(() => summariseChange(props.incomeChange, true))
const expenseChangeSummary = computed(() => summariseChange(props.expenseChange, false))
</script>

<template>
  <section class="space-y-4" aria-labelledby="dashboard-balance-label">
    <div class="space-y-1">
      <div class="flex items-center justify-between gap-3">
        <p
          id="dashboard-balance-label"
          class="text-on-surface-variant font-label text-xs uppercase tracking-[0.2em] font-medium"
        >
          Balance del mes
        </p>
        <!-- Month selector, provided by the view -->
        <div class="-my-3">
          <slot name="period" />
        </div>
      </div>
      <h1
        class="text-[2.75rem] leading-none font-extrabold font-headline tracking-tight tabular-nums"
        :class="totalBalanceClass"
      >
        {{ formatDashboardCurrency(totalBalance) }}
      </h1>
      <p class="text-xs text-on-surface-variant pt-1">{{ subtitle }}</p>
    </div>

    <div class="grid grid-cols-2 gap-3">
      <SurfaceCard class="!p-3.5 space-y-1 min-w-0">
        <span class="text-[10px] text-on-surface-variant uppercase font-bold tracking-wider">Ingresos</span>
        <p
          class="font-headline font-bold text-lg leading-tight tabular-nums truncate"
          :class="monthlyIncome > 0 ? 'text-primary-container' : 'text-[#F3F4F6]'"
        >
          {{ formatDashboardCurrency(monthlyIncome) }}
        </p>
        <p v-if="incomeChangeSummary" class="flex items-center gap-1 text-[11px] text-on-surface-variant">
          <span
            class="material-symbols-outlined text-[14px]"
            :class="incomeChangeSummary.colorClass"
            aria-hidden="true"
          >{{ incomeChangeSummary.icon }}</span>
          {{ incomeChangeSummary.label }}
        </p>
      </SurfaceCard>

      <SurfaceCard class="!p-3.5 space-y-1 min-w-0">
        <span class="text-[10px] text-on-surface-variant uppercase font-bold tracking-wider">Gastos</span>
        <p
          class="font-headline font-bold text-lg leading-tight tabular-nums truncate"
          :class="monthlyExpenses > 0 ? 'text-cero-danger' : 'text-[#F3F4F6]'"
        >
          {{ formatDashboardCurrency(monthlyExpenses) }}
        </p>
        <p v-if="expenseChangeSummary" class="flex items-center gap-1 text-[11px] text-on-surface-variant">
          <span
            class="material-symbols-outlined text-[14px]"
            :class="expenseChangeSummary.colorClass"
            aria-hidden="true"
          >{{ expenseChangeSummary.icon }}</span>
          {{ expenseChangeSummary.label }}
        </p>
      </SurfaceCard>
    </div>
  </section>
</template>
