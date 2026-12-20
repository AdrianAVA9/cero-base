import type { Tone } from './budgetProgress'

export const toneTextClass: Record<Tone, string> = {
  good: 'text-primary-container',
  warning: 'text-amber-400',
  danger: 'text-cero-danger',
  neutral: 'text-on-surface-variant',
}

export const toneBarClass: Record<Tone, string> = {
  good: 'bg-gradient-to-r from-primary-fixed to-primary-container',
  warning: 'bg-amber-400',
  danger: 'bg-cero-danger',
  neutral: 'bg-on-surface-variant',
}

export const toneChipClass: Record<Tone, string> = {
  good: 'bg-primary-container/10 text-primary-container',
  warning: 'bg-amber-400/10 text-amber-400',
  danger: 'bg-cero-danger/10 text-cero-danger',
  neutral: 'bg-surface-container-highest text-on-surface-variant',
}
