import { Button } from '@finobo/ui'
import type { ReactNode } from 'react'
import { createPortal } from 'react-dom'

import { useIsDesktop } from '~/hooks/use-is-desktop'
import * as m from '~/paraglide/messages.js'

import { BackLink } from './BackLink'
import { useOnboardingShell } from './onboarding-shell-context'

export function StepFooter({
  children,
  onBack,
}: {
  children: ReactNode
  /** Replaces the step's back, for a sub-view that steps back within its step. */
  onBack?: () => void
}) {
  const { goBack, actionsSlot } = useOnboardingShell()
  const back = onBack ?? goBack
  const desktop = useIsDesktop()

  if (desktop) {
    return (
      actionsSlot &&
      createPortal(
        <div className="grid items-center pt-5 pb-8">
          {back && (
            <div className="mx-auto col-start-1 row-start-1 w-full max-w-236 px-8">
              <BackLink onClick={back} className="min-h-12" />
            </div>
          )}
          <div className="pointer-events-none mx-auto col-start-1 row-start-1 flex w-full max-w-(--step-width) justify-end px-(--step-gutter)">
            <div className="pointer-events-auto flex w-60 [&>*]:min-h-12 [&>*]:w-full [&>*]:whitespace-normal">
              {children}
            </div>
          </div>
        </div>,
        actionsSlot,
      )
    )
  }

  return (
    <div className="mt-auto flex items-stretch gap-2 sm:items-center sm:justify-between">
      {back && (
        <Button
          type="button"
          variant="outline"
          className="min-h-12 min-w-24 flex-1 basis-0 px-0 sm:flex-none sm:basis-auto sm:px-6"
          onClick={back}
        >
          {m.onboarding_back()}
        </Button>
      )}
      {/* The primary hugs its label and the back takes the rest, so a pending spinner can grow (docs/design/layout.md).
          min-w-0 lets a long label wrap instead of pushing the row off-screen.
          sm:ml-auto keeps it on the right on a step with no back. */}
      <div className="flex min-w-0 max-sm:only:grow sm:ml-auto [&>*]:min-h-12 [&>*]:min-w-0 [&>*]:whitespace-normal [&>*]:text-balance [&>*]:leading-tight">
        {children}
      </div>
    </div>
  )
}
