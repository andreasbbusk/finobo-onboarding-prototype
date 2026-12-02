import { Button } from '@finobo/ui'
import type { ReactNode } from 'react'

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
  const { goBack } = useOnboardingShell()
  const back = onBack ?? goBack

  return (
    // mt-auto sits the buttons at the bottom of a short step on a phone, within thumb reach.
    // Desktop keeps them under the content, where the eye already is. In two columns the row sits at the
    // bottom of the step's column and the shell puts the back link at the bottom of the left one.
    <div className="mt-auto flex items-stretch gap-2 sm:items-center sm:justify-between lg:mt-2 lg:in-data-[layout=split]:mt-auto">
      {back && (
        <>
          <Button
            type="button"
            variant="outline"
            className="min-h-12 min-w-24 flex-1 basis-0 px-0 sm:flex-none sm:basis-auto sm:px-6 lg:hidden"
            onClick={back}
          >
            {m.onboarding_back()}
          </Button>
          <BackLink onClick={back} className="max-lg:hidden lg:in-data-[layout=split]:hidden" />
        </>
      )}
      {/* The primary hugs its label and the back takes the rest, so a pending spinner can grow (docs/design/layout.md).
          min-w-0 lets a long label wrap instead of pushing the row off-screen.
          sm:ml-auto keeps it on the right on a step with no back. */}
      <div className="flex min-w-0 max-sm:only:grow sm:ml-auto lg:[&>*]:min-w-60 [&>*]:min-h-12 [&>*]:min-w-0 [&>*]:whitespace-normal [&>*]:text-balance [&>*]:leading-tight">
        {children}
      </div>
    </div>
  )
}
