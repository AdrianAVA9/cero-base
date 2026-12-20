<script setup lang="ts">
import { computed, ref } from 'vue'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import DashboardBudgetRow from '@/app/components/dashboard/DashboardBudgetRow.vue'
import type { BudgetSummaryDto, UnbudgetedSpendingDto } from '@/services/dashboardService'
import { describeBudgetPace, getBudgetPace } from '@/app/views/dashboard/utils/budgetProgress'
import { formatDashboardCurrency } from '@/app/views/dashboard/utils/dashboardFormatters'
import { monthName, type DashboardPeriod } from '@/app/views/dashboard/utils/dashboardPeriod'
import { toneBarClass, toneChipClass } from '@/app/views/dashboard/utils/toneClasses'

/** Budgets shown before the list has to be expanded. They arrive most used first. */
const COLLAPSED_BUDGET_COUNT = 5

const props = defineProps<{
  budgets: BudgetSummaryDto[]
  unbudgetedSpending: UnbudgetedSpendingDto
  period: DashboardPeriod
}>()

const isExpanded = ref(false)

const pace = computed(() => getBudgetPace(props.budgets, props.period))
const summary = computed(() => describeBudgetPace(pace.value, props.period))

const canExpand = computed(() => props.budgets.length > COLLAPSED_BUDGET_COUNT)
const visibleBudgets = computed(() =>
  isExpanded.value ? props.budgets : props.budgets.slice(0, COLLAPSED_BUDGET_COUNT),
)

const spentBarWidth = computed(() => `${Math.min(pace.value.percentage, 100)}%`)
const todayMarkerLeft = computed(() => `${props.period.elapsedRatio * 100}%`)
const progressLabel = computed(() => {
  const spent = `Has gastado el ${Math.round(pace.value.percentage)}% del presupuesto`
  return props.period.isCurrent
    ? `${spent} y ha pasado el ${Math.round(props.period.elapsedRatio * 100)}% del mes`
    : spent
})

const unbudgetedLabel = computed(() => {
  const count = props.unbudgetedSpending.categoryCount
  return count === 1 ? 'Gastos en 1 categoría sin límite' : `Gastos en ${count} categorías sin límite`
})

const createBudgetRoute = computed(() => ({
  name: 'BudgetCreate',
  query: { month: props.period.month.toString(), year: props.period.year.toString() },
}))
</script>

<template>
  <section aria-labelledby="dashboard-budget-title">
    <SurfaceCard class="!p-5 !rounded-2xl space-y-4">
      <div class="flex justify-between items-center gap-3">
        <h2 id="dashboard-budget-title" class="font-headline font-bold text-lg">Presupuesto del mes</h2>
        <router-link
          v-if="budgets.length > 0"
          :to="{ name: 'BudgetList' }"
          class="text-primary-container text-sm font-medium h-11 -my-3 flex items-center"
        >
          Ajustar
        </router-link>
      </div>

      <template v-if="budgets.length > 0">
        <div class="flex justify-between items-center gap-3">
          <p class="text-sm text-on-surface-variant tabular-nums">
            <span class="text-[#F3F4F6] font-headline font-bold text-xl">
              {{ formatDashboardCurrency(pace.totalSpent) }}
            </span>
            de {{ formatDashboardCurrency(pace.totalBudget) }}
          </p>
          <span
            class="text-xs font-bold px-2 py-1 rounded-lg shrink-0"
            :class="toneChipClass[summary.tone]"
          >
            {{ summary.label }}
          </span>
        </div>

        <!-- Spent so far against how much of the month has gone by -->
        <div role="img" :aria-label="progressLabel">
          <div class="relative">
            <div class="w-full bg-surface-container-highest h-2.5 rounded-full overflow-hidden">
              <div class="h-full rounded-full" :class="toneBarClass[summary.tone]" :style="{ width: spentBarWidth }" />
            </div>
            <div
              v-if="period.isCurrent"
              class="absolute -top-1.5 -bottom-1.5 w-0.5 bg-[#F3F4F6] rounded-full"
              :style="{ left: todayMarkerLeft }"
            />
          </div>
          <div class="relative h-5 mt-1.5 text-[10px] text-on-surface-variant">
            <span
              v-if="period.isCurrent"
              class="absolute -translate-x-1/2 font-semibold text-[#F3F4F6]"
              :style="{ left: todayMarkerLeft }"
            >Hoy</span>
            <span class="absolute right-0 tabular-nums">{{ Math.round(pace.percentage) }}%</span>
          </div>
        </div>

        <p class="text-sm text-on-surface leading-relaxed tabular-nums">{{ summary.message }}</p>

        <div class="pt-2 space-y-1">
          <p class="text-xs text-on-surface-variant font-medium">Por categoría</p>
          <ul id="dashboard-budget-list">
            <li v-for="budget in visibleBudgets" :key="budget.id">
              <DashboardBudgetRow :budget="budget" />
            </li>
          </ul>
        </div>

        <button
          v-if="canExpand"
          type="button"
          class="w-full h-11 rounded-xl bg-surface-container-high hover:bg-surface-variant transition-colors text-[#F3F4F6] font-bold text-sm flex items-center justify-center gap-1"
          aria-controls="dashboard-budget-list"
          :aria-expanded="isExpanded"
          @click="isExpanded = !isExpanded"
        >
          {{ isExpanded ? 'Ver menos' : `Ver los ${budgets.length}` }}
          <span class="material-symbols-outlined text-[18px]" aria-hidden="true">
            {{ isExpanded ? 'expand_less' : 'expand_more' }}
          </span>
        </button>
      </template>

      <template v-else>
        <p class="text-sm text-on-surface-variant leading-relaxed">
          Todavía no tienes presupuestos para {{ monthName(period.month) }}.
          Define cuánto quieres gastar por categoría y aquí verás si vas al día.
        </p>
        <router-link
          :to="createBudgetRoute"
          class="inline-flex items-center justify-center h-11 px-5 rounded-xl bg-primary-container text-on-primary font-bold text-sm hover:brightness-110 transition-all"
        >
          Crear presupuesto
        </router-link>
      </template>

      <!-- Spending in categories that have no budget -->
      <router-link
        v-if="unbudgetedSpending.amount > 0"
        :to="{ name: 'Activity' }"
        class="flex items-center justify-between gap-3 -mx-2 px-2 py-2.5 rounded-lg transition-colors hover:bg-surface-container"
      >
        <div class="flex items-center gap-3 min-w-0">
          <span class="material-symbols-outlined text-[20px] text-on-surface-variant shrink-0" aria-hidden="true">
            help
          </span>
          <div class="min-w-0">
            <h3 class="font-bold text-sm text-on-surface">Sin presupuesto</h3>
            <p class="text-xs text-on-surface-variant truncate">{{ unbudgetedLabel }}</p>
          </div>
        </div>
        <span class="font-headline font-bold text-sm text-[#F3F4F6] tabular-nums shrink-0">
          {{ formatDashboardCurrency(unbudgetedSpending.amount) }}
        </span>
      </router-link>
    </SurfaceCard>
  </section>
</template>
