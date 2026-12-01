import type { AddressSuggestion } from '@finobo/api-contracts/generated/client'
import {
  Button,
  Combobox,
  ErrorText,
  FormField,
  HelperText,
  Label,
  Skeleton,
  Spinner,
} from '@finobo/ui'
import { MapPin } from 'lucide-react'
import { type ReactNode, useId } from 'react'

import * as m from '~/paraglide/messages.js'

import { splitTypedPrefix } from './split-typed-prefix'
import {
  MAX_VISIBLE_SUGGESTIONS,
  useAddressSuggestions,
} from '../../../hooks/use-address-suggestions'

const PIN_SLOT = 'flex h-5 w-4 shrink-0 items-center justify-center self-start'

function SuggestionRow({ suggestion, term }: { suggestion: AddressSuggestion; term: string }) {
  const { typed, rest } = splitTypedPrefix(suggestion.address, term)
  return (
    <>
      <span className={PIN_SLOT}>
        <MapPin
          size={16}
          strokeWidth={1.5}
          className="text-muted-foreground group-aria-selected:text-accent-foreground"
          aria-hidden
        />
      </span>
      <span className="ph-no-capture flex min-w-0 flex-col">
        <span className="text-pretty">
          {typed}
          <span className="font-semibold">{rest}</span>
        </span>
        <span className="text-caption text-muted-foreground group-aria-selected:text-accent-foreground leading-4">
          {suggestion.zipCode} {suggestion.city}
        </span>
      </span>
    </>
  )
}

const skeletonRows = Array.from({ length: MAX_VISIBLE_SUGGESTIONS }, (_, row) => (
  <div key={row} className="flex gap-2 px-2 py-1.5">
    <span className={PIN_SLOT}>
      <Skeleton className="bg-rule size-4 rounded-pill" />
    </span>
    <div className="flex flex-1 flex-col gap-2 pt-1">
      <Skeleton className="bg-rule h-3 w-3/5" />
      <Skeleton className="bg-rule h-3 w-2/5" />
    </div>
  </div>
))

interface AddressSearchFieldProps {
  initialTerm: string
  onSelect: (suggestion: AddressSuggestion) => void
  error?: string
  /** Retries the pick behind `error`; a failed search retries itself as the user types. */
  onRetry?: () => void
  pending?: boolean
  current?: AddressSuggestion
  action?: ReactNode
  autoFocus?: boolean
  onEscape?: () => void
}

export function AddressSearchField({
  initialTerm,
  onSelect,
  error,
  onRetry,
  pending,
  current,
  action,
  autoFocus,
  onEscape,
}: AddressSearchFieldProps) {
  const search = useAddressSuggestions(initialTerm, current)
  const id = useId()
  const errorText = error ?? search.error
  const showHelper = search.status !== 'empty' && !errorText
  const statusMessages: Partial<Record<typeof search.status, string>> = {
    loading: m.onboarding_address_searching(),
    ready: m.onboarding_address_results({ count: search.suggestions.length }),
    empty: m.onboarding_address_no_results(),
  }

  return (
    <FormField invalid={errorText !== undefined}>
      <div className="flex items-baseline justify-between gap-3">
        <Label id={`${id}-label`}>{m.onboarding_address_label()}</Label>
        {action}
      </div>
      <Combobox
        id={id}
        labelledBy={`${id}-label`}
        autoFocus={autoFocus}
        onEscape={onEscape}
        placeholder={m.onboarding_address_placeholder()}
        startAdornment={<MapPin size={16} strokeWidth={1.5} aria-hidden />}
        clearLabel={m.onboarding_address_clear()}
        inputValue={search.term}
        onInputValueChange={search.setTerm}
        items={search.suggestions}
        itemKey={(suggestion) => suggestion.id}
        renderItem={(suggestion) => <SuggestionRow suggestion={suggestion} term={search.term} />}
        onSelect={onSelect}
        loading={search.status === 'loading'}
        loadingFallback={skeletonRows}
        pending={pending}
        pendingFallback={<Spinner size="sm" label={m.onboarding_property_loading()} />}
        statusMessage={statusMessages[search.status] ?? ''}
      />
      {search.status === 'empty' ? (
        <p className="text-small text-pretty text-muted-foreground">
          {m.onboarding_address_no_results()}
        </p>
      ) : null}
      {errorText ? <ErrorText>{errorText}</ErrorText> : null}
      {error && onRetry ? (
        <Button variant="link" className="self-start" onClick={onRetry}>
          {m.error_retry()}
        </Button>
      ) : null}
      {showHelper ? <HelperText>{m.onboarding_address_helper()}</HelperText> : null}
    </FormField>
  )
}

export function AddressEditField({
  onCancel,
  ...props
}: Omit<AddressSearchFieldProps, 'action' | 'autoFocus' | 'onEscape'> & { onCancel: () => void }) {
  return (
    <AddressSearchField
      {...props}
      autoFocus
      onEscape={onCancel}
      action={
        <Button
          variant="link"
          onMouseDown={(event) => event.preventDefault()}
          onClick={onCancel}
          className="shrink-0"
        >
          {m.onboarding_address_cancel()}
        </Button>
      }
    />
  )
}
