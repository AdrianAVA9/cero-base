/**
 * Turns OAuth scopes (`budgets:read`, `offline_access`, ...) into what the consent screen shows.
 * API scopes follow the backend permission names: `{resource}:{read|write|delete}`.
 */

export interface ResourceAccess {
  key: string
  label: string
  /** Material Symbols icon name */
  icon: string
  canRead: boolean
  canWrite: boolean
  canDelete: boolean
}

export interface ConsentAccess {
  /** Financial data the application could reach, one entry per resource. */
  resources: ResourceAccess[]
  /** Account-level access, as ready-to-read sentences. */
  account: string[]
  /** Scopes this screen has no description for; shown verbatim so nothing is hidden from the user. */
  unknown: string[]
}

const RESOURCES: Record<string, { label: string; icon: string }> = {
  budgets: { label: 'Presupuestos', icon: 'account_balance_wallet' },
  expenses: { label: 'Gastos', icon: 'receipt_long' },
  incomes: { label: 'Ingresos', icon: 'payments' },
  invoices: { label: 'Facturas', icon: 'description' },
  categories: { label: 'Categorías', icon: 'category' },
}

const IDENTITY_SCOPES = new Set(['openid', 'profile', 'email', 'roles'])

export function describeScopes(scopes: readonly string[]): ConsentAccess {
  const resources = new Map<string, ResourceAccess>()
  const unknown: string[] = []
  let identity = false
  let offline = false

  for (const scope of scopes) {
    if (IDENTITY_SCOPES.has(scope)) {
      identity = true
      continue
    }
    if (scope === 'offline_access') {
      offline = true
      continue
    }

    const [resourceKey, action, ...rest] = scope.split(':')
    const resource = resourceKey ? RESOURCES[resourceKey] : undefined
    const isAction = action === 'read' || action === 'write' || action === 'delete'
    if (!resource || !resourceKey || !isAction || rest.length > 0) {
      unknown.push(scope)
      continue
    }

    const access =
      resources.get(resourceKey) ??
      ({ key: resourceKey, ...resource, canRead: false, canWrite: false, canDelete: false } satisfies ResourceAccess)
    if (action === 'read') access.canRead = true
    if (action === 'write') access.canWrite = true
    if (action === 'delete') access.canDelete = true
    resources.set(resourceKey, access)
  }

  const account: string[] = []
  if (identity) account.push('Ver tu nombre de usuario y tu correo')
  if (offline) account.push('Mantener el acceso aunque cierres esta ventana, hasta que lo revoques')

  // Keep a stable, meaningful order regardless of how the client listed its scopes.
  const order = Object.keys(RESOURCES)
  return {
    resources: [...resources.values()].sort((a, b) => order.indexOf(a.key) - order.indexOf(b.key)),
    account,
    unknown,
  }
}

/** "Ver, crear y editar" — the non-destructive actions granted on a resource. */
export function describeActions(access: ResourceAccess): string {
  const actions: string[] = []
  if (access.canRead) actions.push('ver')
  if (access.canWrite) actions.push('crear y editar')
  if (actions.length === 0) return ''

  const sentence = actions.join(', ')
  return sentence.charAt(0).toUpperCase() + sentence.slice(1)
}
