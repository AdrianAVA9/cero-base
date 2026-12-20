import { describe, expect, it } from 'vitest'
import { formatBuildLabel, formatVersion } from './appVersion'

describe('formatVersion', () => {
  it('prefixes the version with a v', () => {
    expect(formatVersion({ version: '1.4.2' })).toBe('v1.4.2')
  })

  it('uses the version from package.json by default', () => {
    expect(formatVersion()).toMatch(/^v\d+\.\d+\.\d+$/)
  })
})

describe('formatBuildLabel', () => {
  it('shows the build moment and the commit', () => {
    const label = formatBuildLabel({ time: '2026-12-20T17:16:00', commit: '31a2ce9' })

    expect(label).toContain('2026')
    expect(label).toContain('20')
    expect(label.endsWith(' · 31a2ce9')).toBe(true)
  })

  it('leaves the commit out when the build could not determine it', () => {
    expect(formatBuildLabel({ time: '2026-12-20T17:16:00', commit: '' })).not.toContain('·')
  })

  it('says the date is unknown when the build time is not a date', () => {
    expect(formatBuildLabel({ time: 'nope', commit: 'abc1234' })).toBe('Desconocida · abc1234')
  })
})
