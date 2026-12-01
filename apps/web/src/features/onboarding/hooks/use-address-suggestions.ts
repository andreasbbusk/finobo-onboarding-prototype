import { searchAddressQueryQueryMin } from '@finobo/api-contracts/generated/zod'
import type { AddressSuggestion } from '@finobo/api-contracts/generated/client'
import { useDebouncedValue } from '@tanstack/react-pacer'
import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'

import { onboardingErrorMessage } from '../lib/errors'
import { addressSuggestionsQuery } from '../onboarding.queries'

const SEARCH_DEBOUNCE_MS = 200

export const MAX_VISIBLE_SUGGESTIONS = 8

type AddressSearchStatus = 'idle' | 'loading' | 'ready' | 'empty' | 'error'

export function useAddressSuggestions(initialTerm: string, current?: AddressSuggestion) {
  const [term, setTerm] = useState(initialTerm)
  const trimmed = term.trim()
  const [searchTerm] = useDebouncedValue(trimmed, { wait: SEARCH_DEBOUNCE_MS })

  const query = useQuery({
    ...addressSuggestionsQuery(searchTerm),
    enabled: searchTerm.length >= searchAddressQueryQueryMin,
    placeholderData: (previous) =>
      previous ?? (current && searchTerm === initialTerm.trim() ? [current] : undefined),
  })

  const suggestions = (query.data ?? []).slice(0, MAX_VISIBLE_SUGGESTIONS)
  const settled = searchTerm === trimmed && !query.isFetching
  const error = query.isError ? onboardingErrorMessage(query.error) : undefined

  let status: AddressSearchStatus = 'ready'
  if (trimmed.length < searchAddressQueryQueryMin) status = 'idle'
  else if (error) status = 'error'
  // Results for an older term stay on screen, but count as loading until the typed term's arrive.
  else if (!settled) status = 'loading'
  else if (suggestions.length === 0) status = 'empty'

  return {
    term,
    setTerm,
    status,
    suggestions: status === 'idle' || status === 'error' ? [] : suggestions,
    error,
  }
}
