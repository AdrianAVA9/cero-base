<script setup lang="ts">
import { computed } from 'vue'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import type { MonthlyDataDto } from '@/services/dashboardService'
import { formatDashboardCurrency } from '@/app/views/dashboard/utils/dashboardFormatters'
import { MONTH_SHORT_NAMES, monthName } from '@/app/views/dashboard/utils/dashboardPeriod'

const props = defineProps<{
  /** January to December of `year`, in order. */
  monthlyData: MonthlyDataDto[]
  /** 1-12: the month the dashboard is showing, highlighted in the chart. */
  selectedMonth: number
  year: number
}>()

const peak = computed(() => Math.max(0, ...props.monthlyData.flatMap(m => [m.income, m.expense])))

const bars = computed(() =>
  props.monthlyData.map((data, index) => ({
    label: MONTH_SHORT_NAMES[index] ?? data.month,
    incomeHeight: `${peak.value > 0 ? (data.income / peak.value) * 100 : 0}%`,
    expenseHeight: `${peak.value > 0 ? (data.expense / peak.value) * 100 : 0}%`,
    isSelected: index + 1 === props.selectedMonth,
  })),
)

const chartLabel = computed(() => {
  const selected = props.monthlyData[props.selectedMonth - 1]
  const base = `Ingresos y gastos de enero a diciembre de ${props.year}.`
  if (!selected) return base
  return `${base} En ${monthName(props.selectedMonth)}: ingresos ${formatDashboardCurrency(selected.income)}, `
    + `gastos ${formatDashboardCurrency(selected.expense)}.`
})
</script>

<template>
  <section v-if="peak > 0" aria-labelledby="dashboard-trend-title">
    <SurfaceCard class="!p-5 !rounded-2xl">
      <div class="flex justify-between items-start gap-3 mb-5">
        <div>
          <h2 id="dashboard-trend-title" class="font-headline font-bold text-lg">Tu año {{ year }}</h2>
          <p class="text-xs text-on-surface-variant mt-0.5">Ingresos y gastos por mes</p>
        </div>
        <div class="flex flex-col gap-1 text-[11px] text-on-surface-variant shrink-0">
          <span class="flex items-center gap-1.5"><span class="w-2 h-2 rounded-sm bg-primary-container" />Ingresos</span>
          <span class="flex items-center gap-1.5"><span class="w-2 h-2 rounded-sm bg-cero-danger" />Gastos</span>
        </div>
      </div>

      <!-- Bars and labels share one gapless 12-column grid, so each pair sits above its month -->
      <div class="h-32 grid grid-cols-12 items-end" role="img" :aria-label="chartLabel">
        <div
          v-for="bar in bars"
          :key="bar.label"
          class="h-full flex items-end gap-0.5 px-[3px]"
          :class="{ 'opacity-40': !bar.isSelected }"
        >
          <div class="flex-1 bg-primary-container rounded-t" :style="{ height: bar.incomeHeight }" />
          <div class="flex-1 bg-cero-danger rounded-t" :style="{ height: bar.expenseHeight }" />
        </div>
      </div>
      <div
        class="grid grid-cols-12 mt-2 text-[9px] tracking-tight text-on-surface-variant text-center"
        aria-hidden="true"
      >
        <span
          v-for="bar in bars"
          :key="bar.label"
          :class="{ 'font-bold text-[#F3F4F6]': bar.isSelected }"
        >{{ bar.label }}</span>
      </div>
    </SurfaceCard>
  </section>
</template>
