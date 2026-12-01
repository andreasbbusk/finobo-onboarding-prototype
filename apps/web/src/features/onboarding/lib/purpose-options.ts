import type { GoalInputKind } from '@finobo/api-contracts/generated/client'

/** The goals the purpose step offers. `other` is the free-text note, not a choice. */
export type PurposeOption = Exclude<GoalInputKind, 'other'>

/** Display order and priority order: Paper's "Formål styrer metrikken", 1 to 6. The web owns this order. */
export const PURPOSE_OPTIONS = [
  'renovation',
  'investing',
  'room',
  'purchase',
  'overview',
  'move',
] as const satisfies readonly PurposeOption[]

export function orderPurposeOptions(selected: readonly PurposeOption[]): PurposeOption[] {
  return PURPOSE_OPTIONS.filter((option) => selected.includes(option))
}
