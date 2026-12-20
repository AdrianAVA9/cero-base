/** Public files that should not go through PWA or auth heuristics (must match static files under wwwroot / Vite public). */
const WELL_KNOWN_STATIC_PATHS = new Set(['/robots.txt', '/sitemap.xml', '/favicon.ico'])

export const OAUTH_CONSENT_PATH = '/auth/consent'

function isWellKnownStaticPath(path: string): boolean {
  return WELL_KNOWN_STATIC_PATHS.has(path)
}

/**
 * True when the app runs as an installed PWA (home screen / "Add to Home Screen").
 * - `(display-mode: standalone|fullscreen)`: standard signal (Android PWA, modern browsers).
 * - `navigator.standalone` on iOS Safari when opened from the home screen icon.
 */
export function isInstalledPwaDisplayMode(): boolean {
  if (typeof window === 'undefined') return false
  if (window.matchMedia('(display-mode: standalone)').matches) return true
  if (window.matchMedia('(display-mode: fullscreen)').matches) return true
  const { standalone } = window.navigator as Navigator & { standalone?: boolean }
  return standalone === true
}

/**
 * When the installed app opens, avoid showing marketing/public routes; send users to
 * the app entry so auth rules can send them to login or the dashboard.
 */
export function getInstalledPwaRedirectForPath(path: string): string | null {
  if (isWellKnownStaticPath(path)) return null
  if (!isInstalledPwaDisplayMode()) return null
  const isAuthDomain = path.startsWith('/auth')
  const isAppDomain = path.startsWith('/app')
  const isAdminDomain = path.startsWith('/admin')
  const isPublicDomain = !isAuthDomain && !isAppDomain && !isAdminDomain
  if (isPublicDomain) return '/app'
  return null
}

/**
 * Canonical auth-vs-route rules shared by the router guard and post-session bootstrap.
 * Keep in sync with router beforeEach in router/index.ts.
 */
export function getAuthRedirectForPath(
  path: string,
  isAuthenticated: boolean,
): string | null {
  if (isWellKnownStaticPath(path)) return null
  // The OAuth consent screen lives in the auth domain but is for signed-in users. When the session
  // is missing it recovers by itself (back through the authorization endpoint, which keeps the
  // original request), so it is never redirected from here.
  if (path === OAUTH_CONSENT_PATH) return null
  const isAuthDomain = path.startsWith('/auth')
  const isAppDomain = path.startsWith('/app')
  const isAdminDomain = path.startsWith('/admin')
  const isPublicDomain = !isAuthDomain && !isAppDomain && !isAdminDomain

  if ((isPublicDomain || isAuthDomain) && isAuthenticated) {
    return '/app'
  }

  if ((isAppDomain || isAdminDomain) && !isAuthenticated) {
    return '/auth/login'
  }

  return null
}
