import { createContext, use, useLayoutEffect } from 'react'

export interface OnboardingAdvisor {
  message: string
  focusKey: string
  /** The part of `message` the bubble sets large. */
  emphasis?: string
  /** The message shows the lead's own data, so replays hide it. */
  masked?: boolean
}

interface OnboardingShellContextValue {
  showAdvisor: (advisor: OnboardingAdvisor) => void
  /** Undefined on the last step. */
  goNext: (() => void) | undefined
  /** Undefined on the first step. */
  goBack: (() => void) | undefined
}

export const OnboardingShellContext = createContext<OnboardingShellContextValue | null>(null)

export function useOnboardingShell() {
  const shell = use(OnboardingShellContext)
  if (!shell) throw new Error('useOnboardingShell must be used inside OnboardingShell')
  return shell
}

/**
 * Shows the step's advisor message in the shell. The shell lives in the layout so it
 * stays mounted across steps, while the message depends on the step's own state.
 */
export function useOnboardingAdvisor(
  message: string,
  focusKey: string,
  { emphasis, masked }: Pick<OnboardingAdvisor, 'emphasis' | 'masked'> = {},
) {
  const { showAdvisor } = useOnboardingShell()
  useLayoutEffect(
    () => showAdvisor({ message, focusKey, emphasis, masked }),
    [showAdvisor, message, focusKey, emphasis, masked],
  )
}
