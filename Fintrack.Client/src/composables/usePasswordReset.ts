import { ref } from 'vue';
import api from '@/services/api';

/** Shape of the error body ASP.NET Core Identity returns (ProblemDetails with optional validation errors). */
interface ApiErrorBody {
  detail?: string;
  errors?: Record<string, string[]>;
}

function getErrorBody(e: unknown): ApiErrorBody | undefined {
  return (e as { response?: { data?: ApiErrorBody } })?.response?.data;
}

export function usePasswordReset() {
  const isLoading = ref(false);
  const error = ref('');
  const success = ref(false);

  const sendResetLink = async (email: string): Promise<boolean> => {
    isLoading.value = true;
    error.value = '';
    success.value = false;
    try {
      // ASP.NET Core Identity endpoint from MapIdentityApi
      await api.post('/forgotPassword', { email });
      success.value = true;
      return true;
    } catch (e: unknown) {
      error.value = getErrorBody(e)?.detail ?? 'Something went wrong. Please try again.';
      return false;
    } finally {
      isLoading.value = false;
    }
  };

  const resetPassword = async (email: string, resetCode: string, newPassword: string): Promise<boolean> => {
    isLoading.value = true;
    error.value = '';
    success.value = false;
    try {
      // ASP.NET Core Identity endpoint from MapIdentityApi
      await api.post('/resetPassword', { email, resetCode, newPassword });
      success.value = true;
      return true;
    } catch (e: unknown) {
      const detail = getErrorBody(e)?.detail ?? '';
      const errors = getErrorBody(e)?.errors;
      if (errors) {
        const msgs = Object.values(errors).flat() as string[];
        error.value = msgs.join(' ');
      } else {
        error.value = detail || 'Failed to reset password. The link may have expired.';
      }
      return false;
    } finally {
      isLoading.value = false;
    }
  };

  return {
    isLoading,
    error,
    success,
    sendResetLink,
    resetPassword,
  };
}
