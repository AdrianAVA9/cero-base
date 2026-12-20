import { ref } from 'vue'
import { registerSW } from 'virtual:pwa-register'

/** How often an open app asks the server for a new version. */
const UPDATE_CHECK_INTERVAL_MS = 60 * 60 * 1000
/** Coming back to the app triggers a check, but not more often than this. */
const MIN_TIME_BETWEEN_CHECKS_MS = 5 * 60 * 1000
/** How long a check waits for a version that started downloading. */
const INSTALL_TIMEOUT_MS = 30_000

export type UpdateCheckResult = 'available' | 'upToDate' | 'failed' | 'unsupported'

/** A new version is downloaded and waiting; installing it reloads the page. */
export const isUpdateAvailable = ref(false)
export const isCheckingForUpdate = ref(false)

let registration: ServiceWorkerRegistration | undefined
let activateUpdate: ((reloadPage?: boolean) => Promise<void>) | undefined
let canReloadNow: () => boolean = () => true
let lastCheckAt = 0

/**
 * Reloading is safe on pages where there is nothing to lose. Forms and sign-in screens are not:
 * a reload there would throw away what the user is typing.
 */
export const isSafeToReload = (route: { path: string; meta: { showMenu?: unknown } }): boolean => {
  if (route.path.startsWith('/auth')) return false
  if (route.path.startsWith('/app')) return route.meta.showMenu === true
  return true
}

/** Installs the waiting version now and reloads the page. */
export const applyUpdate = async (): Promise<void> => {
  await activateUpdate?.(true)
}

/** Installs the waiting version only if the current page can be reloaded without losing work. */
export const applyUpdateWhenSafe = async (): Promise<boolean> => {
  if (!isUpdateAvailable.value || !canReloadNow()) return false
  await applyUpdate()
  return true
}

const waitForInstall = (worker: ServiceWorker): Promise<void> =>
  new Promise((resolve) => {
    const timeout = window.setTimeout(resolve, INSTALL_TIMEOUT_MS)
    worker.addEventListener('statechange', () => {
      if (worker.state !== 'installing') {
        window.clearTimeout(timeout)
        resolve()
      }
    })
  })

/** Asks the server whether there is a newer version and waits for it to finish downloading. */
export const checkForUpdate = async (): Promise<UpdateCheckResult> => {
  if (!registration) return 'unsupported'
  if (isCheckingForUpdate.value) return isUpdateAvailable.value ? 'available' : 'upToDate'

  isCheckingForUpdate.value = true
  lastCheckAt = Date.now()
  try {
    await registration.update()
    if (registration.installing) {
      await waitForInstall(registration.installing)
    }
    if (registration.waiting) {
      isUpdateAvailable.value = true
    }
    return isUpdateAvailable.value ? 'available' : 'upToDate'
  } catch {
    return 'failed'
  } finally {
    isCheckingForUpdate.value = false
  }
}

const checkInBackground = async (): Promise<void> => {
  if (Date.now() - lastCheckAt < MIN_TIME_BETWEEN_CHECKS_MS) return
  await checkForUpdate()
  await applyUpdateWhenSafe()
}

/**
 * Registers the service worker and keeps the app up to date on its own: a new version is installed
 * as soon as it is found, or as soon as the user leaves a page that is not safe to reload.
 * Call once at startup.
 */
export const startAppUpdates = (options: { canReloadNow: () => boolean }): void => {
  if (activateUpdate) return
  canReloadNow = options.canReloadNow

  activateUpdate = registerSW({
    immediate: true,
    onNeedRefresh() {
      isUpdateAvailable.value = true
      void applyUpdateWhenSafe()
    },
    onRegisteredSW(_scriptUrl, registered) {
      if (!registered) return
      registration = registered

      // An installed app can stay open for days, so it cannot rely on page loads to find updates.
      window.setInterval(() => void checkInBackground(), UPDATE_CHECK_INTERVAL_MS)
      document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'visible') void checkInBackground()
      })
    },
  })
}
