import api from '@/services/api'

export interface ConsentDetails {
  clientId: string
  clientName: string
  scopes: string[]
  alreadyGranted: boolean
}

const CONSENT_URL = '/api/v1/oauth/consent'

export async function getConsentDetails(clientId: string, scopes: readonly string[]): Promise<ConsentDetails> {
  const response = await api.get<ConsentDetails>(CONSENT_URL, {
    params: { clientId, scope: scopes.join(' ') },
  })
  return response.data
}

/** Records that the signed-in user allows `clientId` to use `scopes`. */
export async function grantConsent(clientId: string, scopes: readonly string[]): Promise<void> {
  await api.post(CONSENT_URL, { clientId, scopes })
}
