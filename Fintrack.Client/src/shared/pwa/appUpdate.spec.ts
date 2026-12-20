import { beforeEach, describe, expect, it, vi } from 'vitest'

interface RegisterOptions {
  onNeedRefresh?: () => void
  onRegisteredSW?: (scriptUrl: string, registration: ServiceWorkerRegistration | undefined) => void
}

const activate = vi.fn(async () => {})
let registerOptions: RegisterOptions = {}

vi.mock('virtual:pwa-register', () => ({
  registerSW: (options: RegisterOptions) => {
    registerOptions = options
    return activate
  },
}))

const load = () => import('./appUpdate')

const fakeRegistration = (overrides: Partial<Record<'update' | 'waiting' | 'installing', unknown>> = {}) =>
  ({
    update: vi.fn(async () => {}),
    waiting: null,
    installing: null,
    ...overrides,
  }) as unknown as ServiceWorkerRegistration

describe('appUpdate', () => {
  beforeEach(() => {
    vi.resetModules()
    activate.mockClear()
    registerOptions = {}
  })

  describe('isSafeToReload', () => {
    it('allows a reload on the main app screens', async () => {
      const { isSafeToReload } = await load()

      expect(isSafeToReload({ path: '/app/dashboard', meta: { showMenu: true } })).toBe(true)
      expect(isSafeToReload({ path: '/app/activity', meta: { showMenu: true } })).toBe(true)
    })

    it('holds the reload on forms and on the sign-in screens', async () => {
      const { isSafeToReload } = await load()

      expect(isSafeToReload({ path: '/app/expenses/new', meta: {} })).toBe(false)
      expect(isSafeToReload({ path: '/app/settings/categories/income/new', meta: {} })).toBe(false)
      expect(isSafeToReload({ path: '/auth/login', meta: {} })).toBe(false)
    })

    it('allows a reload on public pages', async () => {
      const { isSafeToReload } = await load()

      expect(isSafeToReload({ path: '/', meta: {} })).toBe(true)
    })
  })

  it('installs a new version on its own when the page can be reloaded', async () => {
    const { startAppUpdates, isUpdateAvailable } = await load()
    startAppUpdates({ canReloadNow: () => true })

    registerOptions.onNeedRefresh?.()
    await Promise.resolve()

    expect(isUpdateAvailable.value).toBe(true)
    expect(activate).toHaveBeenCalledWith(true)
  })

  it('waits while the user is on a form, then installs once they leave it', async () => {
    const { startAppUpdates, applyUpdateWhenSafe, isUpdateAvailable } = await load()
    let onForm = true
    startAppUpdates({ canReloadNow: () => !onForm })

    registerOptions.onNeedRefresh?.()
    await Promise.resolve()

    expect(isUpdateAvailable.value).toBe(true)
    expect(activate).not.toHaveBeenCalled()

    onForm = false
    expect(await applyUpdateWhenSafe()).toBe(true)
    expect(activate).toHaveBeenCalledWith(true)
  })

  it('does nothing when there is no new version waiting', async () => {
    const { startAppUpdates, applyUpdateWhenSafe } = await load()
    startAppUpdates({ canReloadNow: () => true })

    expect(await applyUpdateWhenSafe()).toBe(false)
    expect(activate).not.toHaveBeenCalled()
  })

  it('installs on demand even where an automatic reload is held back', async () => {
    const { startAppUpdates, applyUpdate } = await load()
    startAppUpdates({ canReloadNow: () => false })

    await applyUpdate()

    expect(activate).toHaveBeenCalledWith(true)
  })

  describe('checkForUpdate', () => {
    it('reports that checking is not possible before the service worker is registered', async () => {
      const { checkForUpdate } = await load()

      expect(await checkForUpdate()).toBe('unsupported')
    })

    it('reports the app as up to date when the server has nothing newer', async () => {
      const { startAppUpdates, checkForUpdate, isCheckingForUpdate } = await load()
      const registration = fakeRegistration()
      startAppUpdates({ canReloadNow: () => true })
      registerOptions.onRegisteredSW?.('/sw.js', registration)

      expect(await checkForUpdate()).toBe('upToDate')
      expect(registration.update).toHaveBeenCalledOnce()
      expect(isCheckingForUpdate.value).toBe(false)
    })

    it('reports a new version when one is downloaded and waiting', async () => {
      const { startAppUpdates, checkForUpdate, isUpdateAvailable } = await load()
      startAppUpdates({ canReloadNow: () => false })
      registerOptions.onRegisteredSW?.('/sw.js', fakeRegistration({ waiting: {} }))

      expect(await checkForUpdate()).toBe('available')
      expect(isUpdateAvailable.value).toBe(true)
    })

    it('reports a failure when the server cannot be reached', async () => {
      const { startAppUpdates, checkForUpdate, isCheckingForUpdate } = await load()
      const update = vi.fn(async () => {
        throw new Error('offline')
      })
      startAppUpdates({ canReloadNow: () => true })
      registerOptions.onRegisteredSW?.('/sw.js', fakeRegistration({ update }))

      expect(await checkForUpdate()).toBe('failed')
      expect(isCheckingForUpdate.value).toBe(false)
    })
  })
})
