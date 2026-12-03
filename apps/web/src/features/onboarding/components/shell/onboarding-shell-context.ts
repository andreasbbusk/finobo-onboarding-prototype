import { createContext, use, useLayoutEffect } from 'react'

export interface OnboardingAdvisor {
  message: string
  focusKey: string
  /** The part of `message` the bubble sets large. */
  emphasis?: string
  /** The message shows the lead's own data, so replays hide it. */
  masked?: boolean
  /** From lg, the subline is a long paragraph and is set smaller. */
  longSubline?: boolean
  /** From lg, the step takes two columns: Anne on the left and the step's content on the right. */
  split?: boolean
}

interface OnboardingShellContextValue {
  /** The left column under Anne, from lg up, for content that belongs beside the step's own. Null until it mounts. */
  asideSlot: HTMLElement | null
  actionsSlot: HTMLElement | null
  /** From lg, the header's left column, where the back sits in place of the logo. */
  backSlot: HTMLElement | null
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
  { emphasis, masked, longSubline, split }: Omit<OnboardingAdvisor, 'message' | 'focusKey'> = {},
) {
  const { showAdvisor } = useOnboardingShell()
  useLayoutEffect(
    () => showAdvisor({ message, focusKey, emphasis, masked, longSubline, split }),
    [showAdvisor, message, focusKey, emphasis, masked, longSubline, split],
  )
}
