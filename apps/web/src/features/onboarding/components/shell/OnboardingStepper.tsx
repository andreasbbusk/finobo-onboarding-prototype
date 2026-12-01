import { StepProgress } from '@finobo/ui'

import * as m from '~/paraglide/messages.js'

/** 1-based page position among the counted pages; `total + 1` once every page is done. */
interface OnboardingProgress {
  current: number
  total: number
}

/** Segmented progress bar with its count, or the completed state after the last counted page. */
export function OnboardingStepper({
  progress: { current, total },
}: {
  progress: OnboardingProgress
}) {
  const label =
    current > total
      ? m.onboarding_progress_complete()
      : m.onboarding_progress_count({ current, total })

  return (
    <StepProgress
      current={current}
      total={total}
      label={label}
      aria-label={m.onboarding_progress_label()}
    />
  )
}
