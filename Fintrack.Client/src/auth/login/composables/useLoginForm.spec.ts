import { beforeEach, describe, expect, it, vi } from 'vitest';
import { useLoginForm } from './useLoginForm';

const loginMock = vi.fn();
const pushMock = vi.fn();
const leaveSpaToMock = vi.fn();
const routeMock: { query: Record<string, unknown> } = { query: {} };

vi.mock('@/composables/useAuth', () => ({
  useAuth: () => ({
    login: loginMock,
  }),
}));

vi.mock('vue-router', () => ({
  useRouter: () => ({
    push: pushMock,
  }),
  useRoute: () => routeMock,
}));

vi.mock('@/shared/utils/oauthReturnUrl', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/shared/utils/oauthReturnUrl')>()),
  leaveSpaTo: (url: string) => leaveSpaToMock(url),
}));

const authorizeUrl = () =>
  `${window.location.origin}/connect/authorize?client_id=app-1&scope=budgets%3Aread`;

describe('useLoginForm', () => {
  beforeEach(() => {
    loginMock.mockReset();
    pushMock.mockReset();
    leaveSpaToMock.mockReset();
    routeMock.query = {};
  });

  it('redirects to /app after successful login', async () => {
    loginMock.mockResolvedValue(true);
    pushMock.mockResolvedValue(undefined);

    const loginForm = useLoginForm();
    loginForm.email.value = 'user@example.com';
    loginForm.password.value = 'pass1234';

    await loginForm.handleLogin();

    expect(loginMock).toHaveBeenCalledWith('user@example.com', 'pass1234');
    expect(pushMock).toHaveBeenCalledWith('/app');
    expect(leaveSpaToMock).not.toHaveBeenCalled();
    expect(loginForm.errorMsg.value).toBe('');
    expect(loginForm.loading.value).toBe(false);
  });

  it('resumes the OAuth authorization request after login when returnUrl is trusted', async () => {
    loginMock.mockResolvedValue(true);
    routeMock.query = { returnUrl: authorizeUrl() };

    await useLoginForm().handleLogin();

    expect(leaveSpaToMock).toHaveBeenCalledWith(authorizeUrl());
    expect(pushMock).not.toHaveBeenCalled();
  });

  it('ignores an untrusted returnUrl and goes to /app', async () => {
    loginMock.mockResolvedValue(true);
    pushMock.mockResolvedValue(undefined);
    routeMock.query = { returnUrl: 'https://evil.example/connect/authorize?client_id=app-1' };

    await useLoginForm().handleLogin();

    expect(leaveSpaToMock).not.toHaveBeenCalled();
    expect(pushMock).toHaveBeenCalledWith('/app');
  });

  it('sets error message and avoids redirect when login fails', async () => {
    loginMock.mockResolvedValue(false);
    routeMock.query = { returnUrl: authorizeUrl() };

    const loginForm = useLoginForm();
    loginForm.email.value = 'user@example.com';
    loginForm.password.value = 'bad-pass';

    await loginForm.handleLogin();

    expect(pushMock).not.toHaveBeenCalled();
    expect(leaveSpaToMock).not.toHaveBeenCalled();
    expect(loginForm.errorMsg.value).toBe('Correo o contraseña inválidos.');
    expect(loginForm.loading.value).toBe(false);
  });
});
