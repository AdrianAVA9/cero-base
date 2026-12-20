import { ref } from 'vue';
import { useRoute, useRouter } from 'vue-router';
import { useAuth } from '@/composables/useAuth';
import { leaveSpaTo, parseAuthorizeReturnUrl } from '@/shared/utils/oauthReturnUrl';

export function useLoginForm() {
  const { login } = useAuth();
  const router = useRouter();
  const route = useRoute();

  const email = ref('');
  const password = ref('');
  const errorMsg = ref('');
  const loading = ref(false);

  const handleLogin = async () => {
    loading.value = true;
    errorMsg.value = '';

    const success = await login(email.value, password.value);
    loading.value = false;

    if (success) {
      // Login was requested by an OAuth client: resume its authorization request.
      const authorizeRequest = parseAuthorizeReturnUrl(route.query.returnUrl);
      if (authorizeRequest) {
        leaveSpaTo(authorizeRequest.url);
        return;
      }

      await router.push('/app');
      return;
    }

    errorMsg.value = 'Correo o contraseña inválidos.';
  };

  return {
    email,
    password,
    errorMsg,
    loading,
    handleLogin,
  };
}
