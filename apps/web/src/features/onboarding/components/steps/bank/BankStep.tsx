import { Button } from '@finobo/ui'
import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'

import * as m from '~/paraglide/messages.js'

import { onboardingErrorMessage } from '../../../lib/errors'
import { banksQuery } from '../../../onboarding.queries'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'
import { BankSearchField } from './BankSearchField'
import { SelectedBank } from './SelectedBank'

export function BankStep() {
  const { goNext } = useOnboardingShell()
  const bank = useOnboardingStore((state) => state.bank)
  const suggestion = useOnboardingStore((state) => state.home?.suggestedBank?.name ?? null)
  const setBank = useOnboardingStore((state) => state.setBank)
  const banks = useQuery(banksQuery)
  // The suggestion is only shown; it is stored when the customer continues with it.
  const shown = bank ?? suggestion
  const confirming = bank === null && suggestion !== null
  useOnboardingAdvisor(
    confirming
      ? m.onboarding_advisor_bank_registered({ bank: suggestion })
      : m.onboarding_advisor_bank(),
    // A new key would move focus from Skift to the advisor heading.
    'bank',
  )
  const [editing, setEditing] = useState(false)
  const [focusChange, setFocusChange] = useState(false)
  // A retry after an error keeps the error status, so fetching decides between skeleton and error.
  const error = banks.isError && !banks.isFetching ? onboardingErrorMessage(banks.error) : undefined

  function cancel() {
    setEditing(false)
    setFocusChange(true)
  }

  // Focus always goes to Skift: unlike the address step, no advisor heading takes it after a pick.
  function select(name: string) {
    setBank(name)
    cancel()
  }

  // Also the way out of a bank picked by mistake: it clears the choice.
  function skip() {
    setBank(null)
    goNext?.()
  }

  const shared = {
    bankList: banks.data,
    loading: banks.isPending || banks.isFetching,
    error,
    onRetry: () => void banks.refetch(),
    onSelect: select,
  }

  return (
    <div className="flex flex-1 flex-col gap-6">
      <section
        // With no close link, leaving the search unpicked puts the chosen bank back; focus stays where the user went.
        onBlur={(event) => {
          if (editing && !event.currentTarget.contains(event.relatedTarget)) {
            setEditing(false)
            setFocusChange(false)
          }
        }}
      >
        {shown === null ? (
          <BankSearchField {...shared} />
        ) : editing ? (
          <BankSearchField {...shared} onCancel={cancel} />
        ) : (
          <SelectedBank
            bank={shown}
            onChange={() => setEditing(true)}
            autoFocus={focusChange}
            registered={confirming}
          />
        )}
      </section>
      <div className="mt-auto flex flex-col gap-3 lg:mt-2 lg:gap-7">
        <StepFooter
          secondary={
            goNext ? (
              <Button type="button" variant="outline" size="lg" onClick={skip}>
                {m.onboarding_skip_action()}
              </Button>
            ) : null
          }
        >
          <Button
            size="lg"
            disabled={!goNext}
            // Nothing picked is the same as skipping: the step is optional, so there is nothing to ask for.
            onClick={() => {
              if (shown === null) return skip()
              setBank(shown)
              goNext?.()
            }}
            className="w-full"
          >
            {m.onboarding_continue()}
          </Button>
        </StepFooter>
        {goNext ? (
          <p className="text-small text-muted-foreground text-center text-pretty lg:hidden">
            {m.onboarding_bank_skip_prompt()}{' '}
            {/* The ::after is a touch-high hit area, so the inline link keeps the paragraph's line height. */}
            <button
              type="button"
              onClick={skip}
              className="text-foreground focus-visible:ring-ring relative cursor-pointer font-semibold after:absolute after:inset-x-0 after:top-1/2 after:h-touch after:-translate-y-1/2 underline decoration-current/40 underline-offset-2 hover:decoration-current focus-visible:ring-2 focus-visible:outline-none"
            >
              {m.onboarding_skip()}
            </button>
          </p>
        ) : null}
      </div>
    </div>
  )
}
