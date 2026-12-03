import type { AddressSuggestion } from '@finobo/api-contracts/generated/client'
import { Button, riseIn, settle, swapInPlace } from '@finobo/ui'
import { AnimatePresence, motion } from 'motion/react'
import { useState } from 'react'

import { useIsDesktop } from '~/hooks/use-is-desktop'
import * as m from '~/paraglide/messages.js'

import { useOnboardingAdvisor } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'
import { addressAdvisor } from './address-advisor'
import { AddressEditField, AddressSearchField } from './AddressSearchField'
import { PropertyCard } from './PropertyCard'
import { SelectedAddressCard } from './SelectedAddressCard'
import { type AddressStepState, useAddressStep } from '../../../hooks/use-address-step'

export function AddressStep() {
  const step = useAddressStep()
  const desktop = useIsDesktop()
  // A home restored from storage opens on the found view, with no search to exit first.
  const [foundShown, setFoundShown] = useState(step.address !== null)
  // On a phone the swap matches the original flow. On desktop the advisor waits until the
  // search has faded, which is what starts the column glide.
  const found = desktop ? foundShown : step.address !== null
  useOnboardingAdvisor(
    addressAdvisor({
      foundShown: found,
      property: step.pending ? null : step.property,
      lookupResult: step.lookupResult,
    }),
    found ? 'address-found' : 'address-search',
    { split: found },
  )

  return (
    // The shell rises the step in. Desktop fades in place while the column glides.
    // Phone rises between search and found, and nothing squashes the height.
    <AnimatePresence
      mode="wait"
      initial={false}
      onExitComplete={() => setFoundShown(step.address !== null)}
    >
      {step.address ? (
        <FoundView key="found" address={step.address} step={step} glideLayout={desktop} />
      ) : (
        <motion.div
          key="search"
          initial="hidden"
          animate="visible"
          exit="exit"
          variants={desktop ? swapInPlace : riseIn}
        >
          <AddressSearchField
            initialTerm={step.draft}
            onSelect={step.select}
            error={step.error}
            onRetry={step.retry}
            pending={step.pending}
          />
        </motion.div>
      )}
    </AnimatePresence>
  )
}

function FoundView({
  address,
  step,
  glideLayout,
}: {
  address: AddressSuggestion
  step: AddressStepState
  /** Desktop only: the column is moving, so this block waits and then glides with it. */
  glideLayout: boolean
}) {
  // The column is gliding when this mounts. The buttons wait out that fade, so their own move
  // does not start while the column is still on its way.
  const [settled, setSettled] = useState(false)
  return (
    <motion.div
      className="relative flex flex-col gap-6"
      initial="hidden"
      animate="visible"
      exit="exit"
      variants={glideLayout ? swapInPlace : riseIn}
      onAnimationComplete={glideLayout ? () => setSettled(true) : undefined}
    >
      <AnimatePresence mode="popLayout" initial={false}>
        <motion.div
          key={step.editing ? `edit-${step.retryKey}` : 'card'}
          initial="hidden"
          animate="visible"
          exit="exit"
          variants={swapInPlace}
        >
          {step.editing ? (
            <AddressEditField
              initialTerm={step.draft}
              current={step.failed ?? address}
              onSelect={step.select}
              error={step.error}
              onRetry={step.retry}
              pending={step.pending}
              onCancel={step.cancel}
            />
          ) : (
            <SelectedAddressCard
              address={address}
              onChange={step.edit}
              autoFocus={step.focusChange}
            />
          )}
        </motion.div>
      </AnimatePresence>
      <motion.div
        layout={!glideLayout || settled ? 'position' : false}
        transition={settle}
        className="flex flex-col gap-6"
      >
        {step.property ? (
          <>
            <PropertyCard
              property={step.property}
              typeFound={step.lookupResult?.propertyType != null}
              onChange={step.correct}
              showMissing={step.tried}
            />
            <StepFooter>
              <Button size="lg" disabled={step.pending} onClick={step.next} className="w-full">
                {m.onboarding_continue()}
              </Button>
            </StepFooter>
          </>
        ) : null}
      </motion.div>
    </motion.div>
  )
}
