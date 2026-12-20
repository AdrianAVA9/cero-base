<script setup lang="ts">
import { computed } from 'vue'
import type { RouteLocationRaw } from 'vue-router'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import type { TransactionDto } from '@/services/dashboardService'
import { useActionSheetStore } from '@/stores/useActionSheetStore'
import {
  formatDashboardCurrency,
  formatDashboardDate,
} from '@/app/views/dashboard/utils/dashboardFormatters'

const VISIBLE_TRANSACTION_COUNT = 5

const props = defineProps<{
  /** Latest transactions, newest first. */
  transactions: TransactionDto[]
}>()

const actionSheet = useActionSheetStore()

const visibleTransactions = computed(() => props.transactions.slice(0, VISIBLE_TRANSACTION_COUNT))

/** Ids arrive prefixed with their kind ("exp_…", "inc_…"); the edit routes take the bare id. */
const editRoute = (transaction: TransactionDto): RouteLocationRaw => ({
  name: transaction.type === 'Income' ? 'IncomeEdit' : 'ExpenseEdit',
  params: { id: transaction.id.includes('_') ? transaction.id.split('_')[1] : transaction.id },
})

/** A split expense names its first category and how many more it covers. */
const categoryLabel = (transaction: TransactionDto): string =>
  transaction.categoryCount > 1
    ? `${transaction.categoryName} y ${transaction.categoryCount - 1} más`
    : transaction.categoryName
</script>

<template>
  <section class="space-y-4" aria-labelledby="dashboard-activity-title">
    <div class="flex justify-between items-center">
      <h2 id="dashboard-activity-title" class="font-headline font-bold text-xl tracking-tight">
        Actividad reciente
      </h2>
      <router-link
        v-if="transactions.length > 0"
        :to="{ name: 'Activity' }"
        class="text-primary-container text-sm font-medium h-11 flex items-center"
      >
        Ver toda
      </router-link>
    </div>

    <ul v-if="transactions.length > 0" class="space-y-1">
      <li v-for="transaction in visibleTransactions" :key="transaction.id">
        <router-link :to="editRoute(transaction)" class="block">
          <SurfaceCard class="!p-4 flex items-center justify-between gap-3 transition-colors hover:bg-surface-container">
            <div class="flex items-center gap-4 min-w-0">
              <div class="w-12 h-12 rounded-xl bg-surface-container flex items-center justify-center shrink-0">
                <span
                  class="material-symbols-outlined"
                  :style="{ color: transaction.categoryColor || '#fff' }"
                  aria-hidden="true"
                >{{ transaction.categoryIcon || 'payments' }}</span>
              </div>
              <div class="min-w-0">
                <p class="font-bold text-sm truncate">{{ transaction.description }}</p>
                <p class="text-xs text-on-surface-variant truncate">
                  {{ categoryLabel(transaction) }}, {{ formatDashboardDate(transaction.date) }}
                </p>
              </div>
            </div>
            <span
              class="font-headline font-bold text-sm sm:text-base tabular-nums shrink-0"
              :class="transaction.amount >= 0 ? 'text-primary-container' : 'text-cero-danger'"
            >
              {{ transaction.amount >= 0 ? '+' : '' }}{{ formatDashboardCurrency(transaction.amount) }}
            </span>
          </SurfaceCard>
        </router-link>
      </li>
    </ul>

    <SurfaceCard v-else class="!p-5 space-y-4">
      <p class="text-sm text-on-surface-variant leading-relaxed">
        Registra tu primer gasto o ingreso y aparecerá aquí.
      </p>
      <button
        type="button"
        class="inline-flex items-center justify-center h-11 px-5 rounded-xl bg-surface-container-high hover:bg-surface-variant transition-colors text-[#F3F4F6] font-bold text-sm"
        @click="actionSheet.openNewEntry()"
      >
        Registrar movimiento
      </button>
    </SurfaceCard>
  </section>
</template>
