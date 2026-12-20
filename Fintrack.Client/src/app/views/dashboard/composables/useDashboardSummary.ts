import { onMounted, ref, toValue, watch, type MaybeRefOrGetter } from 'vue'
import dashboardService, { type DashboardSummaryDto } from '@/services/dashboardService'
import { getReferenceDate } from '../utils/dashboardPeriod'

/**
 * Loads the dashboard summary for a month and reloads it when the month changes.
 * The previous summary stays in place while a new one loads, so the screen does not blank out.
 */
export const useDashboardSummary = (month: MaybeRefOrGetter<number>, year: MaybeRefOrGetter<number>) => {
  const dashboardData = ref<DashboardSummaryDto | null>(null)
  /** The month `dashboardData` belongs to. It trails the requested month while a new one loads. */
  const loadedMonth = ref(toValue(month))
  const loadedYear = ref(toValue(year))
  const isLoading = ref(true)
  const hasError = ref(false)
  let latestRequest = 0

  const fetchDashboardData = async (): Promise<void> => {
    const requestId = ++latestRequest
    const requestedMonth = toValue(month)
    const requestedYear = toValue(year)

    try {
      isLoading.value = true
      hasError.value = false
      const summary = await dashboardService.getDashboardSummary(getReferenceDate(requestedMonth, requestedYear))
      // A slower response for a month the user already left must not overwrite the current one.
      if (requestId === latestRequest) {
        dashboardData.value = summary
        loadedMonth.value = requestedMonth
        loadedYear.value = requestedYear
      }
    } catch (error) {
      if (requestId === latestRequest) {
        dashboardData.value = null
        hasError.value = true
      }
      console.error('Failed to fetch dashboard data:', error)
    } finally {
      if (requestId === latestRequest) {
        isLoading.value = false
      }
    }
  }

  onMounted(fetchDashboardData)
  watch([() => toValue(month), () => toValue(year)], fetchDashboardData)

  return {
    dashboardData,
    loadedMonth,
    loadedYear,
    hasError,
    isLoading,
    fetchDashboardData,
  }
}
