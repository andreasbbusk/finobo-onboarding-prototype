import type { ListBanksResponse } from '@finobo/api-contracts/generated/client'
import { Button, Combobox, ErrorText, FormField, HelperText, Label, Skeleton } from '@finobo/ui'
import { Landmark } from 'lucide-react'
import { useId, useState } from 'react'

import * as m from '~/paraglide/messages.js'

import { bankRows, matchingBanks, MAX_VISIBLE_BANKS } from '../../../lib/banks'

const skeletonRows = Array.from({ length: MAX_VISIBLE_BANKS }, (_, row) => (
  <div key={row} className="flex items-center gap-2 px-2 py-1.5">
    <span className="flex h-5 w-4 shrink-0 items-center justify-center">
      <Skeleton className="bg-rule size-4 rounded-pill" />
    </span>
    <Skeleton className="bg-rule h-3 w-3/5" />
  </div>
))

interface BankSearchFieldProps {
  bankList: ListBanksResponse | undefined
  loading: boolean
  error?: string
  /** Asks for a pick, after a continue with none. */
  required?: string
  onRetry: () => void
  onSelect: (bank: string) => void
  /** Set while changing a picked bank: focuses the search, and Escape goes back to the pick. */
  onCancel?: () => void
}

export function BankSearchField({
  bankList,
  loading,
  error,
  required,
  onRetry,
  onSelect,
  onCancel,
}: BankSearchFieldProps) {
  const [term, setTerm] = useState('')
  const id = useId()
  const matches = matchingBanks(bankList?.banks ?? [], term)
  const other = bankList?.other ?? null
  const options = bankRows(matches, other)
  const empty = !loading && !error && term.trim() !== '' && matches.length === 0
  const noResults = other
    ? m.onboarding_bank_no_results_other({ other: other.name })
    : m.onboarding_bank_no_results()

  const message = error ?? required

  return (
    <FormField invalid={message !== undefined}>
      <Label id={`${id}-label`}>{m.onboarding_bank_label()}</Label>
      <Combobox
        id={id}
        labelledBy={`${id}-label`}
        hasError={message !== undefined}
        autoFocus={onCancel !== undefined}
        onEscape={onCancel}
        placeholder={m.onboarding_bank_placeholder()}
        startAdornment={<Landmark size={16} strokeWidth={1.5} aria-hidden />}
        clearLabel={m.onboarding_bank_clear()}
        inputValue={term}
        onInputValueChange={setTerm}
        items={options}
        itemKey={(bank) => bank.name}
        renderItem={({ name }) => (
          <>
            <Landmark
              size={16}
              strokeWidth={1.5}
              className="text-muted-foreground group-aria-selected:text-accent-foreground shrink-0"
              aria-hidden
            />
            <span className="min-w-0 text-pretty">{name}</span>
          </>
        )}
        onSelect={(bank) => onSelect(bank.name)}
        loading={loading}
        loadingFallback={skeletonRows}
        statusMessage={empty ? noResults : m.onboarding_bank_results({ count: options.length })}
        listNote={
          empty ? (
            <p className="text-small text-pretty text-muted-foreground px-3 pt-3">{noResults}</p>
          ) : null
        }
      />
      {empty && !other ? (
        <p className="text-small text-pretty text-muted-foreground">{noResults}</p>
      ) : null}
      <ErrorText>{message}</ErrorText>
      {error ? (
        <Button variant="link" className="self-start" onClick={onRetry}>
          {m.error_retry()}
        </Button>
      ) : null}
      {!empty && !message ? <HelperText>{m.onboarding_bank_helper()}</HelperText> : null}
    </FormField>
  )
}
