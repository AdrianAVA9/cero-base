import { mount, flushPromises } from '@vue/test-utils'
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { createRouter, createMemoryHistory } from 'vue-router'
import DashboardView from './DashboardView.vue'
import MonthPicker from '@/app/components/common/MonthPicker.vue'
import dashboardService, {
  type BudgetSummaryDto,
  type DashboardSummaryDto,
} from '@/services/dashboardService'
import { useActionSheetStore } from '@/stores/useActionSheetStore'
import { formatDashboardCurrency } from './utils/dashboardFormatters'

vi.mock('@/services/dashboardService', () => ({
  default: { getDashboardSummary: vi.fn() },
}))

const Stub = { template: '<div />' }

const budget = (categoryName: string, spentAmount: number, totalBudget: number): BudgetSummaryDto => ({
  id: `id-${categoryName}`,
  categoryName,
  totalBudget,
  spentAmount,
  remainingAmount: totalBudget - spentAmount,
  percentage: (spentAmount / totalBudget) * 100,
  icon: null,
  color: null,
})

const monthlyData = (overrides: Record<number, { income: number; expense: number }> = {}) =>
  Array.from({ length: 12 }, (_, index) => ({
    month: `M${index + 1}`,
    income: overrides[index + 1]?.income ?? 0,
    expense: overrides[index + 1]?.expense ?? 0,
  }))

const emptySummary = (): DashboardSummaryDto => ({
  totalBalance: 0,
  monthlyIncome: 0,
  monthlyExpenses: 0,
  incomeChangePercentage: null,
  expenseChangePercentage: null,
  monthlyData: monthlyData(),
  topSpendingCategories: [],
  recentTransactions: [],
  topBudgets: [],
  unbudgetedSpending: { amount: 0, categoryCount: 0 },
})

const fullSummary = (): DashboardSummaryDto => ({
  totalBalance: 437_600,
  monthlyIncome: 1_250_000,
  monthlyExpenses: 812_400,
  incomeChangePercentage: 4.2,
  expenseChangePercentage: 12,
  monthlyData: monthlyData({ 11: { income: 1_200_000, expense: 725_000 }, 12: { income: 1_250_000, expense: 812_400 } }),
  topSpendingCategories: [
    { categoryName: 'Supermercado', amount: 228_000, percentage: 28, color: null },
    { categoryName: 'Alquiler', amount: 200_000, percentage: 25, color: null },
    { categoryName: 'Restaurantes', amount: 132_000, percentage: 16, color: null },
  ],
  recentTransactions: [
    {
      id: 'exp_11111111-1111-1111-1111-111111111111',
      description: 'Soda Tapia',
      categoryName: 'Restaurantes',
      categoryIcon: 'restaurant',
      categoryColor: null,
      date: '2026-12-19T00:00:00Z',
      amount: -12_800,
      type: 'Expense',
      categoryCount: 2,
    },
    {
      id: 'inc_22222222-2222-2222-2222-222222222222',
      description: 'Salario',
      categoryName: 'Ingreso',
      categoryIcon: 'payments',
      categoryColor: null,
      date: '2026-12-15T00:00:00Z',
      amount: 625_000,
      type: 'Income',
      categoryCount: 1,
    },
  ],
  topBudgets: [
    budget('Restaurantes', 132_000, 120_000),
    budget('Alquiler', 200_000, 200_000),
    budget('Supermercado', 228_000, 250_000),
    budget('Transporte', 68_000, 90_000),
    budget('Servicios', 51_000, 85_000),
    budget('Entretenimiento', 38_400, 80_000),
    budget('Salud', 25_000, 75_000),
  ],
  unbudgetedSpending: { amount: 70_000, categoryCount: 2 },
})

async function mountView() {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', name: 'Dashboard', component: DashboardView },
      { path: '/activity', name: 'Activity', component: Stub },
      { path: '/budgets', name: 'BudgetList', component: Stub },
      { path: '/budgets/new', name: 'BudgetCreate', component: Stub },
      { path: '/budgets/:id', name: 'BudgetDetails', component: Stub },
      { path: '/expenses/:id/edit', name: 'ExpenseEdit', component: Stub },
      { path: '/incomes/:id/edit', name: 'IncomeEdit', component: Stub },
    ],
  })
  await router.push('/')
  await router.isReady()

  const pinia = createPinia()
  setActivePinia(pinia)
  const wrapper = mount(DashboardView, { global: { plugins: [router, pinia] } })
  await flushPromises()
  return wrapper
}

describe('DashboardView.vue', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    // Only the clock is faked: 20 December 2026, day 20 of 31.
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 11, 20, 15, 30, 0))
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it('asks for the current month and shows its balance, income and expenses', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    expect(dashboardService.getDashboardSummary).toHaveBeenCalledTimes(1)
    expect(vi.mocked(dashboardService.getDashboardSummary).mock.calls[0]![0]).toMatch(/^2026-12-20T15:30:00/)
    const text = wrapper.text()
    expect(text).toContain('Balance del mes')
    expect(text).toContain(formatDashboardCurrency(437_600))
    expect(text).toContain('Día 20 de 31')
    expect(text).toContain('4% más que en nov')
    expect(text).toContain('12% más que en nov')
  })

  it('shows the budget total, the pace against today and the daily allowance', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    const text = wrapper.text()
    expect(text).toContain(`${formatDashboardCurrency(742_400)} de ${formatDashboardCurrency(900_000)}`)
    expect(text).toContain('Vas adelantado')
    expect(text).toContain('Hoy')
    expect(text).toContain(`${formatDashboardCurrency(157_600 / 11)} por día`)
  })

  it('lists the five most used budgets with their state and expands to show them all', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    const list = () => wrapper.get('#dashboard-budget-list')
    expect(list().findAll('li')).toHaveLength(5)
    expect(list().text()).toContain(`Excedido por ${formatDashboardCurrency(12_000)}`)
    expect(list().text()).toContain('Usado por completo')
    expect(list().text()).toContain(`Cerca del límite: quedan ${formatDashboardCurrency(22_000)}`)
    expect(list().text()).not.toContain('Salud')

    const toggle = wrapper.get('button[aria-controls="dashboard-budget-list"]')
    expect(toggle.text()).toContain('Ver los 7')
    await toggle.trigger('click')

    expect(list().findAll('li')).toHaveLength(7)
    expect(list().text()).toContain('Salud')
    expect(toggle.text()).toContain('Ver menos')
    expect(toggle.attributes('aria-expanded')).toBe('true')
  })

  it('links each budget to its detail and reports spending without a budget', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    expect(wrapper.get('#dashboard-budget-list a').attributes('href')).toBe('/budgets/id-Restaurantes')
    expect(wrapper.text()).toContain('Sin presupuesto')
    expect(wrapper.text()).toContain('Gastos en 2 categorías sin límite')
    expect(wrapper.text()).toContain(formatDashboardCurrency(70_000))
  })

  it('shows where the money goes, with the rest grouped as other categories', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    const text = wrapper.text()
    expect(text).toContain('En qué se va tu dinero')
    expect(text).toContain('Otras categorías')
    expect(text).toContain(formatDashboardCurrency(252_400))
  })

  it('draws the twelve months of the year and highlights the one on screen', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    expect(wrapper.text()).toContain('Tu año 2026')
    const chart = wrapper.get('[aria-labelledby="dashboard-trend-title"] [role="img"]')
    expect(chart.element.children).toHaveLength(12)
    const dimmed = Array.from(chart.element.children).filter(bar => bar.classList.contains('opacity-40'))
    expect(dimmed).toHaveLength(11)
    expect(chart.element.children[11]!.classList.contains('opacity-40')).toBe(false)
    expect(wrapper.text()).toContain('ene')
    expect(wrapper.text()).toContain('dic')
  })

  it('links recent transactions to their edit screen and names split expenses', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())

    const wrapper = await mountView()

    const activity = wrapper.get('[aria-labelledby="dashboard-activity-title"]')
    const links = activity.findAll('li a').map(a => a.attributes('href'))
    expect(links).toEqual([
      '/expenses/11111111-1111-1111-1111-111111111111/edit',
      '/incomes/22222222-2222-2222-2222-222222222222/edit',
    ])
    expect(activity.text()).toContain('Restaurantes y 1 más')
    expect(activity.text()).toContain('Ver toda')
  })

  it('guides a new user with empty states instead of blank sections', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(emptySummary())

    const wrapper = await mountView()

    const text = wrapper.text()
    expect(text).toContain('Aún no hay movimientos en diciembre.')
    expect(text).toContain('Todavía no tienes presupuestos para diciembre.')
    expect(text).not.toContain('En qué se va tu dinero')
    expect(text).not.toContain('Tu año 2026')
    expect(text).not.toContain('que en nov')

    const createBudget = wrapper.findAll('a').find(a => a.text() === 'Crear presupuesto')
    expect(createBudget?.attributes('href')).toBe('/budgets/new?month=12&year=2026')

    const register = wrapper.findAll('button').find(b => b.text() === 'Registrar movimiento')
    await register!.trigger('click')
    expect(useActionSheetStore().isNewEntryOpen).toBe(true)
  })

  it('reloads for the chosen month and shows it as closed, without pace figures', async () => {
    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())
    const wrapper = await mountView()

    const picker = wrapper.getComponent(MonthPicker)
    picker.vm.$emit('update:month', 11)
    await flushPromises()

    expect(dashboardService.getDashboardSummary).toHaveBeenCalledTimes(2)
    expect(dashboardService.getDashboardSummary).toHaveBeenLastCalledWith('2026-11-01T12:00:00Z')
    const text = wrapper.text()
    expect(text).toContain('Mes cerrado')
    expect(text).toContain('que en oct')
    expect(text).not.toContain('Hoy')
    expect(text).not.toContain('por día')
    expect(text).toContain('Dentro del presupuesto')
  })

  it('offers a retry when the summary cannot be loaded', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    vi.mocked(dashboardService.getDashboardSummary).mockRejectedValueOnce(new Error('network'))
    const wrapper = await mountView()

    expect(wrapper.text()).toContain('No se pudieron cargar los datos')

    vi.mocked(dashboardService.getDashboardSummary).mockResolvedValue(fullSummary())
    await wrapper.get('button').trigger('click')
    await flushPromises()

    expect(wrapper.text()).toContain('Balance del mes')
  })
})
