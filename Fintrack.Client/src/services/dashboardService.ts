import api from './api';

/** One month of the reference year. The list always holds January to December, in order. */
export interface MonthlyDataDto {
  month: string;
  income: number;
  expense: number;
}

export interface CategorySummaryDto {
  categoryName: string;
  amount: number;
  percentage: number;
  color: string | null;
}

export interface BudgetSummaryDto {
  id: string;
  categoryName: string;
  totalBudget: number;
  spentAmount: number;
  remainingAmount: number;
  percentage: number;
  icon: string | null;
  color: string | null;
}

/** Spending of the month in categories that have no budget. */
export interface UnbudgetedSpendingDto {
  amount: number;
  categoryCount: number;
}

export interface TransactionDto {
  id: string;
  description: string;
  categoryName: string;
  categoryIcon: string | null;
  categoryColor: string | null;
  date: string;
  amount: number;
  type: 'Income' | 'Expense';
  /** Distinct categories the transaction is split across; `categoryName` is the first one. */
  categoryCount: number;
}

export interface DashboardSummaryDto {
  totalBalance: number;
  monthlyIncome: number;
  monthlyExpenses: number;
  /** Null when the previous month has nothing to compare against. */
  incomeChangePercentage: number | null;
  /** Null when the previous month has nothing to compare against. */
  expenseChangePercentage: number | null;
  monthlyData: MonthlyDataDto[];
  topSpendingCategories: CategorySummaryDto[];
  recentTransactions: TransactionDto[];
  /** Every budget of the month, most used first. */
  topBudgets: BudgetSummaryDto[];
  unbudgetedSpending: UnbudgetedSpendingDto;
}

const dashboardService = {
  async getDashboardSummary(referenceDate?: string): Promise<DashboardSummaryDto> {
    const params = referenceDate ? { referenceDate } : {};
    const response = await api.get<DashboardSummaryDto>('/api/v1/dashboard/summary', { params });
    return response.data;
  },
};

export default dashboardService;
