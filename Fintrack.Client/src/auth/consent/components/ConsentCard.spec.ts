import { mount } from '@vue/test-utils'
import { describe, expect, it } from 'vitest'
import ConsentCard from './ConsentCard.vue'
import { describeScopes } from '@/auth/consent/consentScopes'

const createWrapper = (overrides: Record<string, unknown> = {}) =>
  mount(ConsentCard, {
    props: {
      clientName: 'App One',
      userName: 'user@example.com',
      redirectHost: 'client.example',
      access: describeScopes(['budgets:read', 'budgets:write', 'expenses:delete', 'offline_access', 'mystery']),
      submitting: false,
      errorMsg: '',
      ...overrides,
    },
  })

const buttonByText = (wrapper: ReturnType<typeof createWrapper>, text: string) =>
  wrapper.findAll('button').find((b) => b.text().includes(text))!

describe('ConsentCard.vue', () => {
  it('names the application, the signed-in account and where the user returns to', () => {
    const text = createWrapper().text()

    expect(text).toContain('¿Permitir que App One acceda a tu cuenta?')
    expect(text).toContain('user@example.com')
    expect(text).toContain('client.example')
  })

  it('lists every requested access, including scopes it cannot describe', () => {
    const wrapper = createWrapper()
    const items = wrapper.findAll('li').map((li) => li.text())

    expect(items).toHaveLength(4)
    expect(items[0]).toContain('Presupuestos')
    expect(items[0]).toContain('Ver, crear y editar')
    expect(items[1]).toContain('Gastos')
    expect(items[2]).toContain('hasta que lo revoques')
    expect(items[3]).toContain('mystery')
  })

  it('calls out permanent deletion only on resources that grant it', () => {
    const items = createWrapper().findAll('li')

    expect(items[0]!.text()).not.toContain('Eliminar de forma permanente')
    expect(items[1]!.text()).toContain('Eliminar de forma permanente')
  })

  it('emits allow and deny from their buttons', async () => {
    const wrapper = createWrapper()

    await buttonByText(wrapper, 'Permitir acceso').trigger('click')
    await buttonByText(wrapper, 'No permitir').trigger('click')

    expect(wrapper.emitted('allow')).toHaveLength(1)
    expect(wrapper.emitted('deny')).toHaveLength(1)
  })

  it('disables both buttons while the decision is being sent', () => {
    const wrapper = createWrapper({ submitting: true })

    for (const button of wrapper.findAll('button')) {
      expect(button.attributes('disabled')).toBeDefined()
    }
  })

  it('announces a save error', () => {
    const wrapper = createWrapper({ errorMsg: 'No se pudo guardar tu decisión.' })

    expect(wrapper.find('[role="alert"]').text()).toBe('No se pudo guardar tu decisión.')
  })

  it('omits the account and return lines when they are unknown', () => {
    const text = createWrapper({ userName: null, redirectHost: null }).text()

    expect(text).not.toContain('Sesión iniciada como')
    expect(text).not.toContain('volverás a')
  })
})
