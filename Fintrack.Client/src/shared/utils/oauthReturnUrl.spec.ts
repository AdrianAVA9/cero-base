import { describe, expect, it } from 'vitest'
import { buildDeniedUrl, parseAuthorizeReturnUrl } from './oauthReturnUrl'

const ORIGIN = 'https://cerobase.com'
const VALID =
  `${ORIGIN}/connect/authorize?client_id=app-1&response_type=code` +
  '&redirect_uri=https%3A%2F%2Fclient.example%2Fcallback&scope=budgets%3Aread%20expenses%3Aread&state=xyz'

describe('parseAuthorizeReturnUrl', () => {
  it('returns the request for a same-origin authorization URL', () => {
    const request = parseAuthorizeReturnUrl(VALID, ORIGIN)

    expect(request).toEqual({
      url: VALID,
      clientId: 'app-1',
      scopes: ['budgets:read', 'expenses:read'],
      redirectHost: 'client.example',
    })
  })

  it.each([
    ['another origin', 'https://evil.example/connect/authorize?client_id=app-1'],
    ['a look-alike host', 'https://cerobase.com.evil.example/connect/authorize?client_id=app-1'],
    ['another scheme', 'http://cerobase.com/connect/authorize?client_id=app-1'],
    ['another path on this origin', `${ORIGIN}/app/dashboard?client_id=app-1`],
    ['a path that only starts like the endpoint', `${ORIGIN}/connect/authorize/../../x?client_id=app-1`],
    ['a relative URL', '/connect/authorize?client_id=app-1'],
    ['a protocol-relative URL', '//evil.example/connect/authorize?client_id=app-1'],
    ['a javascript URL', 'javascript:alert(1)'],
    ['a request without client_id', `${ORIGIN}/connect/authorize?scope=budgets%3Aread`],
    ['an empty string', ''],
  ])('rejects %s', (_label, value) => {
    expect(parseAuthorizeReturnUrl(value, ORIGIN)).toBeNull()
  })

  it.each([[undefined], [null], [['a', 'b']], [42]])('rejects non-string value %j', (value) => {
    expect(parseAuthorizeReturnUrl(value, ORIGIN)).toBeNull()
  })

  it('returns no scopes and no redirect host when they are absent or malformed', () => {
    const request = parseAuthorizeReturnUrl(
      `${ORIGIN}/connect/authorize?client_id=app-1&redirect_uri=not-a-url`,
      ORIGIN,
    )

    expect(request?.scopes).toEqual([])
    expect(request?.redirectHost).toBeNull()
  })
})

describe('buildDeniedUrl', () => {
  it('keeps the original parameters and marks the request as denied', () => {
    const request = parseAuthorizeReturnUrl(VALID, ORIGIN)!

    const denied = new URL(buildDeniedUrl(request))

    expect(denied.origin + denied.pathname).toBe(`${ORIGIN}/connect/authorize`)
    expect(denied.searchParams.get('consent')).toBe('denied')
    expect(denied.searchParams.get('client_id')).toBe('app-1')
    expect(denied.searchParams.get('state')).toBe('xyz')
  })
})
