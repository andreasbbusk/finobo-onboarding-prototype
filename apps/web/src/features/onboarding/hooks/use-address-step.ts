import type { AddressSuggestion } from '@finobo/api-contracts/generated/client'
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'

import { useOnboardingShell } from '../components/shell/onboarding-shell-context'
import { onboardingErrorMessage } from '../lib/errors'
import { focusFirstInvalid } from '../lib/focus-invalid'
import { glideToTop } from '../lib/glide-to-top'
import { trackAddressFound } from '../lib/tracking'
import { isPropertyComplete } from '../lib/property'
import { fetchProperty } from '../onboarding.queries'
import { useOnboardingStore } from '../onboarding.store'

export function useAddressStep() {
  const { goNext } = useOnboardingShell()
  const home = useOnboardingStore((state) => state.home)
  const bank = useOnboardingStore((state) => state.bank)
  const setHome = useOnboardingStore((state) => state.setHome)
  const setBank = useOnboardingStore((state) => state.setBank)
  const setRegisteredLoans = useOnboardingStore((state) => state.setRegisteredLoans)
  const patchHomeProperty = useOnboardingStore((state) => state.patchHomeProperty)
  const [editing, setEditing] = useState(false)
  const [busy, setBusy] = useState(false)
  const [focusChange, setFocusChange] = useState(false)
  // The gaps in the property are marked from the first continue on.
  const [tried, setTried] = useState(false)
  const enrich = useMutation({ mutationFn: fetchProperty })

  // The suggestion whose lookup failed. It reopens the field with its text.
  const failed = enrich.isError ? enrich.variables : undefined
  // A new pick shows once its lookup is back and the page has glided to the top; busy spans both.
  // Until then the old home stays on screen, and only Continue is locked.
  const address = home?.address ?? null
  const property = home?.property ?? null
  const canContinue = !busy && isPropertyComplete(property)

  function next() {
    if (canContinue) return goNext?.()
    setTried(true)
    focusFirstInvalid()
  }

  async function select(suggestion: AddressSuggestion) {
    if (suggestion.id === address?.id) return cancel()
    const first = home === null
    setBusy(true)
    const glide = glideToTop()
    const lookup = await enrich.mutateAsync(suggestion).catch(() => null)
    await glide
    if (lookup) {
      trackAddressFound()
      const lookupResult = lookup.property
      // A confirmed suggestion belongs to the home that produced it. A bank the customer picked stays.
      if (bank !== null && bank === home?.suggestedBank?.name) setBank(null)
      setHome({
        address: suggestion,
        lookupResult,
        property: lookupResult,
        suggestedBank: lookup.suggestedBank,
      })
      setRegisteredLoans(lookup.registeredLoans)
      setEditing(false)
      setFocusChange(!first)
    }
    setBusy(false)
  }

  function edit() {
    if (enrich.isError) enrich.reset()
    setEditing(true)
  }

  function cancel() {
    if (enrich.isError) enrich.reset()
    setEditing(false)
    setFocusChange(true)
  }

  return {
    address,
    property,
    pending: busy,
    lookupResult: home?.lookupResult ?? null,
    editing: editing || failed !== undefined,
    error: failed ? onboardingErrorMessage(enrich.error) : undefined,
    draft: failed?.displayLabel ?? address?.address ?? '',
    failed,
    retryKey: failed ? enrich.submittedAt : 0,
    // The search view never remounts and its list is closed after a pick, so the error needs its own way back.
    retry: failed ? () => void select(failed) : undefined,
    focusChange,
    tried,
    select,
    edit,
    cancel,
    next,
    correct: patchHomeProperty,
  }
}

export type AddressStepState = ReturnType<typeof useAddressStep>
