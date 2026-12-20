import { beforeEach, describe, expect, it, vi } from 'vitest'
import { useConsent } from './useConsent'

const getConsentDetailsMock = vi.fn()
const grantConsentMock = vi.fn()
const leaveSpaToMock = vi.fn()
const routeMock: { query: Record<string, unknown> } = { query: {} }

vi.mock('vue-router', () => ({
  useRoute: () => routeMock,
}))

vi.mock('@/auth/consent/consentService', () => ({
  getConsentDetails: (...args: unknown[]) => getConsentDetailsMock(...args),
  grantConsent: (...args: unknown[]) => grantConsentMock(...args),
}))

vi.mock('@/shared/utils/oauthReturnUrl', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/shared/utils/oauthReturnUrl')>()),
  leaveSpaTo: (url: string) => leaveSpaToMock(url),
}))

const authorizeUrl = () =>
  `${window.location.origin}/connect/authorize?client_id=app-1` +
  '&redirect_uri=https%3A%2F%2Fclient.example%2Fcb&scope=budgets%3Aread%20expenses%3Adelete&state=xyz'

const details = (overrides: Record<string, unknown> = {}) => ({
  clientId: 'app-1',
  clientName: 'App One',
  scopes: ['budgets:read', 'expenses:delete'],
  alreadyGranted: false,
  ...overrides,
})

const httpError = (status: number) => ({ response: { status } })

describe('useConsent', () => {
  beforeEach(() => {
    getConsentDetailsMock.mockReset()
    grantConsentMock.mockReset()
    leaveSpaToMock.mockReset()
    routeMock.query = { returnUrl: authorizeUrl() }
  })

  describe('load', () => {
    it('shows what the application asks for', async () => {
      getConsentDetailsMock.mockResolvedValue(details())

      const consent = useConsent()
      expect(consent.status.value).toBe('loading')
      await consent.load()

      expect(getConsentDetailsMock).toHaveBeenCalledWith('app-1', ['budgets:read', 'expenses:delete'])
      expect(consent.status.value).toBe('ready')
      expect(consent.clientName.value).toBe('App One')
      expect(consent.redirectHost).toBe('client.example')
      expect(consent.access.value.resources.map((r) => r.key)).toEqual(['budgets', 'expenses'])
      expect(leaveSpaToMock).not.toHaveBeenCalled()
    })

    it('is invalid and asks the server nothing when returnUrl is missing', async () => {
      routeMock.query = {}

      const consent = useConsent()
      await consent.load()

      expect(consent.status.value).toBe('invalid')
      expect(getConsentDetailsMock).not.toHaveBeenCalled()
    })

    it('is invalid when returnUrl points to another site', async () => {
      routeMock.query = { returnUrl: 'https://evil.example/connect/authorize?client_id=app-1' }

      const consent = useConsent()
      await consent.load()

      expect(consent.status.value).toBe('invalid')
      expect(getConsentDetailsMock).not.toHaveBeenCalled()
      expect(leaveSpaToMock).not.toHaveBeenCalled()
    })

    it('continues the request without asking when consent was already given', async () => {
      getConsentDetailsMock.mockResolvedValue(details({ alreadyGranted: true }))

      const consent = useConsent()
      await consent.load()

      expect(leaveSpaToMock).toHaveBeenCalledWith(authorizeUrl())
      expect(consent.status.value).toBe('loading')
    })

    it('goes back through the authorization endpoint when the session expired', async () => {
      getConsentDetailsMock.mockRejectedValue(httpError(401))

      const consent = useConsent()
      await consent.load()

      expect(leaveSpaToMock).toHaveBeenCalledWith(authorizeUrl())
    })

    it.each([[404], [400], [500]])('is unavailable when the server answers %i', async (status) => {
      getConsentDetailsMock.mockRejectedValue(httpError(status))

      const consent = useConsent()
      await consent.load()

      expect(consent.status.value).toBe('unavailable')
      expect(leaveSpaToMock).not.toHaveBeenCalled()
    })
  })

  describe('allow', () => {
    it('records consent for the scopes shown, then continues the request', async () => {
      getConsentDetailsMock.mockResolvedValue(details())
      grantConsentMock.mockResolvedValue(undefined)

      const consent = useConsent()
      await consent.load()
      await consent.allow()

      expect(grantConsentMock).toHaveBeenCalledWith('app-1', ['budgets:read', 'expenses:delete'])
      expect(leaveSpaToMock).toHaveBeenCalledWith(authorizeUrl())
      expect(consent.submitting.value).toBe(true)
    })

    it('stays on the screen with a message when saving fails', async () => {
      getConsentDetailsMock.mockResolvedValue(details())
      grantConsentMock.mockRejectedValue(httpError(500))

      const consent = useConsent()
      await consent.load()
      await consent.allow()

      expect(leaveSpaToMock).not.toHaveBeenCalled()
      expect(consent.submitting.value).toBe(false)
      expect(consent.errorMsg.value).not.toBe('')
    })

    it('does nothing before the request has loaded', async () => {
      const consent = useConsent()

      await consent.allow()

      expect(grantConsentMock).not.toHaveBeenCalled()
    })
  })

  describe('deny', () => {
    it('returns to the authorization endpoint marked as denied, without recording consent', async () => {
      getConsentDetailsMock.mockResolvedValue(details())

      const consent = useConsent()
      await consent.load()
      consent.deny()

      expect(grantConsentMock).not.toHaveBeenCalled()
      expect(leaveSpaToMock).toHaveBeenCalledTimes(1)
      const target = new URL(leaveSpaToMock.mock.calls[0]![0] as string)
      expect(target.pathname).toBe('/connect/authorize')
      expect(target.searchParams.get('consent')).toBe('denied')
      expect(target.searchParams.get('state')).toBe('xyz')
    })
  })
})
