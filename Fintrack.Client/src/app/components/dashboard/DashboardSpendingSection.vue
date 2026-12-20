<script setup lang="ts">
import { computed } from 'vue'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import type { CategorySummaryDto } from '@/services/dashboardService'
import { formatDashboardCurrency } from '@/app/views/dashboard/utils/dashboardFormatters'

/** Used when a category has no colour of its own, so neighbouring segments stay distinguishable. */
const FALLBACK_COLORS = ['#8FA8FF', '#F2A65A', '#C792EA']
const OTHERS_COLOR = '#333539'

const props = defineProps<{
  /** The biggest categories of the month, largest first. */
  categories: CategorySummaryDto[]
  monthlyExpenses: number
}>()

interface Segment {
  name: string
  amount: number
  percentage: number
  color: string
  isOthers: boolean
}

const segments = computed<Segment[]>(() => {
  const top: Segment[] = props.categories.map((category, index) => ({
    name: category.categoryName,
    amount: category.amount,
    percentage: category.percentage,
    color: category.color || FALLBACK_COLORS[index % FALLBACK_COLORS.length]!,
    isOthers: false,
  }))

  const othersAmount = props.monthlyExpenses - top.reduce((sum, s) => sum + s.amount, 0)
  if (othersAmount > 0 && props.monthlyExpenses > 0) {
    top.push({
      name: 'Otras categorías',
      amount: othersAmount,
      percentage: (othersAmount / props.monthlyExpenses) * 100,
      color: OTHERS_COLOR,
      isOthers: true,
    })
  }

  return top
})

const chartLabel = computed(() =>
  segments.value.map(s => `${s.name} ${Math.round(s.percentage)}%`).join(', '),
)
</script>

<template>
  <section v-if="categories.length > 0" aria-labelledby="dashboard-spending-title">
    <SurfaceCard class="!p-5 !rounded-2xl space-y-4">
      <h2 id="dashboard-spending-title" class="font-headline font-bold text-lg">En qué se va tu dinero</h2>

      <div class="flex h-2.5 w-full gap-0.5 rounded-full overflow-hidden" role="img" :aria-label="chartLabel">
        <div
          v-for="segment in segments"
          :key="segment.name"
          class="h-full"
          :style="{ width: `${segment.percentage}%`, backgroundColor: segment.color }"
        />
      </div>

      <ul class="space-y-3 text-sm">
        <li
          v-for="segment in segments"
          :key="segment.name"
          class="flex items-center justify-between gap-3"
          :class="{ 'text-on-surface-variant': segment.isOthers }"
        >
          <span class="flex items-center gap-2.5 min-w-0">
            <span class="w-2.5 h-2.5 rounded-full shrink-0" :style="{ backgroundColor: segment.color }" />
            <span class="truncate">{{ segment.name }}</span>
          </span>
          <span class="shrink-0 tabular-nums">
            <span class="font-semibold">{{ formatDashboardCurrency(segment.amount) }}</span>
            <span class="text-on-surface-variant text-xs ml-2">{{ Math.round(segment.percentage) }}%</span>
          </span>
        </li>
      </ul>
    </SurfaceCard>
  </section>
</template>
