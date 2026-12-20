<script setup lang="ts">
import { computed, ref } from 'vue'
import AppButton from '@/app/components/common/AppButton.vue'
import LoadingIndicator from '@/app/components/common/LoadingIndicator.vue'
import MonthPicker from '@/app/components/common/MonthPicker.vue'
import DashboardBalanceSection from '@/app/components/dashboard/DashboardBalanceSection.vue'
import DashboardBudgetWidget from '@/app/components/dashboard/DashboardBudgetWidget.vue'
import DashboardRecentActivitySection from '@/app/components/dashboard/DashboardRecentActivitySection.vue'
import DashboardSpendingSection from '@/app/components/dashboard/DashboardSpendingSection.vue'
import DashboardYearTrendSection from '@/app/components/dashboard/DashboardYearTrendSection.vue'
import { useDashboardSummary } from './composables/useDashboardSummary'
import { getDashboardPeriod } from './utils/dashboardPeriod'

const today = new Date()
const selectedMonth = ref(today.getMonth() + 1)
const selectedYear = ref(today.getFullYear())

const { dashboardData, loadedMonth, loadedYear, isLoading, hasError, fetchDashboardData } =
  useDashboardSummary(selectedMonth, selectedYear)

// Describes the month of the data on screen, which trails the picker while a new month loads.
const period = computed(() => getDashboardPeriod(loadedMonth.value, loadedYear.value))
</script>

<template>
  <div>
    <LoadingIndicator :is-loading="isLoading && !dashboardData" message="Cargando datos del tablero..." />

    <div
      v-if="dashboardData"
      class="space-y-8 transition-opacity"
      :class="{ 'opacity-60': isLoading }"
      :aria-busy="isLoading"
    >
      <DashboardBalanceSection
        :total-balance="dashboardData.totalBalance"
        :monthly-income="dashboardData.monthlyIncome"
        :monthly-expenses="dashboardData.monthlyExpenses"
        :income-change="dashboardData.incomeChangePercentage"
        :expense-change="dashboardData.expenseChangePercentage"
        :period="period"
      >
        <template #period>
          <MonthPicker
            v-model:month="selectedMonth"
            v-model:year="selectedYear"
            compact
            :highlighted="!period.isCurrent"
          />
        </template>
      </DashboardBalanceSection>

      <DashboardBudgetWidget
        :key="`${loadedYear}-${loadedMonth}`"
        :budgets="dashboardData.topBudgets"
        :unbudgeted-spending="dashboardData.unbudgetedSpending"
        :period="period"
      />

      <DashboardSpendingSection
        :categories="dashboardData.topSpendingCategories"
        :monthly-expenses="dashboardData.monthlyExpenses"
      />

      <DashboardYearTrendSection
        :monthly-data="dashboardData.monthlyData"
        :selected-month="loadedMonth"
        :year="loadedYear"
      />

      <DashboardRecentActivitySection :transactions="dashboardData.recentTransactions" />
    </div>

    <div v-else-if="hasError && !isLoading" class="flex flex-col items-center justify-center min-h-[400px] gap-4">
      <span class="material-symbols-outlined text-cero-danger text-5xl" aria-hidden="true">error</span>
      <h4 class="text-lg font-bold text-[#F3F4F6]">No se pudieron cargar los datos</h4>
      <p class="text-on-surface-variant text-sm text-center">Revisa tu conexión e inténtalo de nuevo.</p>
      <AppButton
        type="button"
        variant="secondary"
        :full-width="false"
        class="!w-auto !px-6 !py-3"
        @click="fetchDashboardData"
      >
        Reintentar
      </AppButton>
    </div>
  </div>
</template>
