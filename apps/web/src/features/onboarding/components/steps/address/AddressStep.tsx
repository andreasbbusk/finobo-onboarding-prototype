import type { AddressSuggestion } from '@finobo/api-contracts/generated/client'
import { Button, riseIn, settle, swapInPlace } from '@finobo/ui'
import { AnimatePresence, motion } from 'motion/react'
import { useState } from 'react'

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
  // A home restored from storage opens on the found view, with no search to exit first.
  const [foundShown, setFoundShown] = useState(step.address !== null)
  useOnboardingAdvisor(
    addressAdvisor({
      foundShown,
      property: step.pending ? null : step.property,
      lookupResult: step.lookupResult,
    }),
    foundShown ? 'address-found' : 'address-search',
    { split: foundShown },
  )
  return (
    // The shell rises the step in, so only the swap between search and found animates here.
    <AnimatePresence
      mode="wait"
      initial={false}
      onExitComplete={() => setFoundShown(step.address !== null)}
    >
      {step.address ? (
        <FoundView key="found" address={step.address} step={step} />
      ) : (
        <motion.div key="search" initial="hidden" animate="visible" exit="exit" variants={riseIn}>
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

function FoundView({ address, step }: { address: AddressSuggestion; step: AddressStepState }) {
  // The shell moves the step to the right column just after this mounts. Gliding then would carry
  // the buttons across the screen, so the glide waits until the view has risen in.
  const [risen, setRisen] = useState(false)
  return (
    <motion.div
      className="relative flex flex-col gap-6"
      initial="hidden"
      animate="visible"
      exit="exit"
      variants={riseIn}
      onAnimationComplete={() => setRisen(true)}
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
        layout={risen ? 'position' : false}
        transition={settle}
        className="flex flex-col gap-6"
      >
        {step.property ? (
          <>
            <PropertyCard
              property={step.property}
              typeFound={step.lookupResult?.propertyType != null}
              onChange={step.correct}
            />
            <StepFooter>
              <Button
                size="lg"
                disabled={!step.canContinue}
                onClick={step.goNext}
                className="w-full"
              >
                {m.onboarding_continue()}
              </Button>
            </StepFooter>
          </>
        ) : null}
      </motion.div>
    </motion.div>
  )
}
