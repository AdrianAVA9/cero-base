import { computed, ref } from 'vue'
import { useRoute } from 'vue-router'
import { getConsentDetails, grantConsent, type ConsentDetails } from '@/auth/consent/consentService'
import { describeScopes } from '@/auth/consent/consentScopes'
import { buildDeniedUrl, leaveSpaTo, parseAuthorizeReturnUrl } from '@/shared/utils/oauthReturnUrl'

/**
 * - `loading`: asking the server what is being requested
 * - `ready`: waiting for the user's decision
 * - `invalid`: the page was opened without a trustworthy authorization request
 * - `unavailable`: the request could not be loaded (unknown application, scope not allowed, network)
 */
export type ConsentStatus = 'loading' | 'ready' | 'invalid' | 'unavailable'

function httpStatus(error: unknown): number | undefined {
  return (error as { response?: { status?: number } })?.response?.status
}

/**
 * Drives the OAuth consent screen: loads what an application is asking for and sends the browser
 * back to the authorization endpoint once the user allows or declines.
 */
export function useConsent() {
  const route = useRoute()
  const request = parseAuthorizeReturnUrl(route.query.returnUrl)

  const status = ref<ConsentStatus>(request ? 'loading' : 'invalid')
  const details = ref<ConsentDetails | null>(null)
  const submitting = ref(false)
  const errorMsg = ref('')

  const access = computed(() => describeScopes(details.value?.scopes ?? []))
  const clientName = computed(() => details.value?.clientName ?? '')
  const redirectHost = request?.redirectHost ?? null

  const load = async () => {
    if (!request) return

    try {
      const result = await getConsentDetails(request.clientId, request.scopes)

      // Nothing to ask: let the authorization endpoint finish the request.
      if (result.alreadyGranted) {
        leaveSpaTo(request.url)
        return
      }

      details.value = result
      status.value = 'ready'
    } catch (error) {
      // Session expired: the authorization endpoint sends the user through login and back here.
      if (httpStatus(error) === 401) {
        leaveSpaTo(request.url)
        return
      }
      status.value = 'unavailable'
    }
  }

  const allow = async () => {
    if (!request || !details.value || submitting.value) return

    submitting.value = true
    errorMsg.value = ''
    try {
      await grantConsent(request.clientId, details.value.scopes)
      leaveSpaTo(request.url)
      // Keep `submitting` on: the page is being replaced.
    } catch (error) {
      if (httpStatus(error) === 401) {
        leaveSpaTo(request.url)
        return
      }
      submitting.value = false
      errorMsg.value = 'No se pudo guardar tu decisión. Revisa tu conexión e inténtalo de nuevo.'
    }
  }

  /** Tells the application the user declined (it receives `access_denied`). */
  const deny = () => {
    if (!request || submitting.value) return
    submitting.value = true
    leaveSpaTo(buildDeniedUrl(request))
  }

  return {
    status,
    clientName,
    redirectHost,
    access,
    submitting,
    errorMsg,
    load,
    allow,
    deny,
  }
}
