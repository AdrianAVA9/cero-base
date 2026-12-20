import { computed, onMounted, ref, watch } from 'vue'
import { useRouter } from 'vue-router'
import { groupTransactionsByDay } from '@/app/components/transaction/transactionGroups'
import transactionService, { type TransactionDto } from '@/services/transactionService'

export function useTransactionsView() {
  const router = useRouter()

  const transactions = ref<TransactionDto[]>([])
  const isLoading = ref(true)
  const selectedYear = ref(new Date().getFullYear())
  const selectedMonth = ref(new Date().getMonth() + 1)
  const selectedType = ref<'All' | 'Income' | 'Expense'>('All')
  const isSearchOpen = ref(false)
  const searchQuery = ref('')

  const normalize = (value: string): string =>
    value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()

  const fetchTransactions = async () => {
    try {
      isLoading.value = true
      transactions.value = await transactionService.getTransactions(
        selectedYear.value,
        selectedMonth.value,
        selectedType.value,
      )
    } catch (error) {
      console.error('Failed to fetch transactions', error)
    } finally {
      isLoading.value = false
    }
  }

  const filteredTransactions = computed(() => {
    const query = searchQuery.value.trim()
    if (!query) return transactions.value

    const normalizedQuery = normalize(query)

    return transactions.value.filter((transaction) => {
      return (
        normalize(transaction.description).includes(normalizedQuery) ||
        normalize(transaction.categoryName).includes(normalizedQuery)
      )
    })
  })

  // Totals follow what is on screen: with a search or type filter they cover the visible entries only.
  const groupedTransactions = computed(() => groupTransactionsByDay(filteredTransactions.value))

  const formatCurrency = (amount: number) =>
    new Intl.NumberFormat('es-CR', { style: 'currency', currency: 'CRC' }).format(amount)

  const navigateToEdit = (transaction: TransactionDto) => {
    const routeName = transaction.type === 'Income' ? 'IncomeEdit' : 'ExpenseEdit'
    const id = transaction.id.includes('_') ? transaction.id.split('_')[1] : transaction.id
    router.push({ name: routeName, params: { id } })
  }

  const toggleSearch = () => {
    isSearchOpen.value = !isSearchOpen.value
    if (isSearchOpen.value) return
    searchQuery.value = ''
  }

  const selectType = (type: 'All' | 'Income' | 'Expense') => {
    selectedType.value = type
  }

  onMounted(fetchTransactions)
  watch([selectedYear, selectedMonth, selectedType], fetchTransactions)

  return {
    groupedTransactions,
    isLoading,
    isSearchOpen,
    navigateToEdit,
    searchQuery,
    selectType,
    selectedMonth,
    selectedType,
    selectedYear,
    toggleSearch,
    formatCurrency,
  }
}
