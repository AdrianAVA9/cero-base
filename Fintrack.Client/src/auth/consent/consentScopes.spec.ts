import { describe, expect, it } from 'vitest'
import { describeActions, describeScopes } from './consentScopes'

describe('describeScopes', () => {
  it('groups API scopes by resource and merges their actions', () => {
    const access = describeScopes(['expenses:delete', 'budgets:read', 'expenses:read', 'budgets:write'])

    expect(access.resources).toEqual([
      { key: 'budgets', label: 'Presupuestos', icon: 'account_balance_wallet', canRead: true, canWrite: true, canDelete: false },
      { key: 'expenses', label: 'Gastos', icon: 'receipt_long', canRead: true, canWrite: false, canDelete: true },
    ])
    expect(access.account).toEqual([])
    expect(access.unknown).toEqual([])
  })

  it('describes identity scopes once, however many were requested', () => {
    const access = describeScopes(['openid', 'profile', 'email'])

    expect(access.account).toEqual(['Ver tu nombre de usuario y tu correo'])
  })

  it('describes offline access as lasting until revoked', () => {
    const access = describeScopes(['offline_access'])

    expect(access.account).toHaveLength(1)
    expect(access.account[0]).toContain('hasta que lo revoques')
  })

  it('surfaces scopes it cannot describe instead of hiding them', () => {
    const access = describeScopes(['budgets:read', 'budgets:admin', 'mystery', 'reports:read', 'budgets:read:extra'])

    expect(access.resources.map((r) => r.key)).toEqual(['budgets'])
    expect(access.unknown).toEqual(['budgets:admin', 'mystery', 'reports:read', 'budgets:read:extra'])
  })

  it('returns nothing for no scopes', () => {
    expect(describeScopes([])).toEqual({ resources: [], account: [], unknown: [] })
  })
})

describe('describeActions', () => {
  const base = { key: 'budgets', label: 'Presupuestos', icon: 'x', canRead: false, canWrite: false, canDelete: false }

  it('lists read and write as one capitalised sentence', () => {
    expect(describeActions({ ...base, canRead: true, canWrite: true })).toBe('Ver, crear y editar')
    expect(describeActions({ ...base, canRead: true })).toBe('Ver')
    expect(describeActions({ ...base, canWrite: true })).toBe('Crear y editar')
  })

  it('leaves delete out, since it is shown on its own line', () => {
    expect(describeActions({ ...base, canDelete: true })).toBe('')
  })
})
