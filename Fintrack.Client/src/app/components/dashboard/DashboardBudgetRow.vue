<script setup lang="ts">
import { computed } from 'vue'
import type { BudgetSummaryDto } from '@/services/dashboardService'
import {
  budgetStatusTone,
  describeBudget,
  getBudgetStatus,
} from '@/app/views/dashboard/utils/budgetProgress'
import { toneBarClass, toneTextClass } from '@/app/views/dashboard/utils/toneClasses'

const props = defineProps<{
  budget: BudgetSummaryDto
}>()

const tone = computed(() => budgetStatusTone[getBudgetStatus(props.budget.spentAmount, props.budget.totalBudget)])

// A budget that is simply on track needs no coloured status line; only its percentage is green.
const statusClass = computed(() => (tone.value === 'good' ? toneTextClass.neutral : toneTextClass[tone.value]))
const percentageClass = computed(() => (tone.value === 'neutral' ? 'text-[#F3F4F6]' : toneTextClass[tone.value]))
</script>

<template>
  <router-link
    :to="{ name: 'BudgetDetails', params: { id: budget.id } }"
    class="block -mx-2 px-2 py-2.5 rounded-lg space-y-2 transition-colors hover:bg-surface-container"
  >
    <div class="flex justify-between items-center gap-3">
      <div class="flex items-center gap-3 min-w-0">
        <span
          class="material-symbols-outlined text-[20px] shrink-0"
          :style="{ color: budget.color || '#bacbbe' }"
          aria-hidden="true"
        >{{ budget.icon || 'category' }}</span>
        <div class="min-w-0">
          <h3 class="font-bold text-sm text-on-surface truncate">{{ budget.categoryName }}</h3>
          <p class="text-xs tabular-nums truncate" :class="statusClass">{{ describeBudget(budget) }}</p>
        </div>
      </div>
      <div class="flex items-center gap-1 shrink-0">
        <span class="font-headline font-bold text-sm tabular-nums" :class="percentageClass">
          {{ Math.round(budget.percentage) }}%
        </span>
        <span class="material-symbols-outlined text-[18px] text-on-surface-variant/50" aria-hidden="true">
          chevron_right
        </span>
      </div>
    </div>

    <div class="w-full bg-surface-container-highest h-1 rounded-full overflow-hidden">
      <div
        class="h-full rounded-full"
        :class="toneBarClass[tone]"
        :style="{ width: `${Math.min(Math.max(budget.percentage, 0), 100)}%` }"
      />
    </div>
  </router-link>
</template>
