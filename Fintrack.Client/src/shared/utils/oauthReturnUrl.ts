/**
 * The OAuth authorization endpoint sends the browser to the SPA (login or consent screen) with the
 * original authorization request as `returnUrl`. The SPA sends the browser back there afterwards.
 *
 * `returnUrl` arrives in the query string, so it is attacker-controllable: it is only honoured when
 * it points at this site's own authorization endpoint. Anything else is ignored (no open redirect).
 */

export const AUTHORIZE_PATH = '/connect/authorize'

export interface AuthorizeRequest {
  /** Absolute URL of the authorization endpoint, including the original request parameters. */
  url: string
  clientId: string
  scopes: string[]
  /** Host the user is sent to once the request completes (from `redirect_uri`), when it is a valid URL. */
  redirectHost: string | null
}

/** Returns the authorization request behind `returnUrl`, or null when it is missing or not trusted. */
export function parseAuthorizeReturnUrl(
  raw: unknown,
  currentOrigin: string = window.location.origin,
): AuthorizeRequest | null {
  if (typeof raw !== 'string' || raw.length === 0) return null

  let parsed: URL
  try {
    parsed = new URL(raw)
  } catch {
    return null
  }

  if (parsed.origin !== currentOrigin) return null
  if (parsed.pathname !== AUTHORIZE_PATH) return null

  const clientId = parsed.searchParams.get('client_id')
  if (!clientId) return null

  const scopes = (parsed.searchParams.get('scope') ?? '').split(' ').filter(Boolean)

  return {
    url: parsed.toString(),
    clientId,
    scopes,
    redirectHost: getHost(parsed.searchParams.get('redirect_uri')),
  }
}

/** The same authorization request, marked as declined by the user. */
export function buildDeniedUrl(request: AuthorizeRequest): string {
  const url = new URL(request.url)
  url.searchParams.set('consent', 'denied')
  return url.toString()
}

/** Full-page navigation: the authorization endpoint is served by the backend, not by the SPA router. */
export function leaveSpaTo(url: string): void {
  window.location.assign(url)
}

function getHost(value: string | null): string | null {
  if (!value) return null
  try {
    return new URL(value).host || null
  } catch {
    return null
  }
}
