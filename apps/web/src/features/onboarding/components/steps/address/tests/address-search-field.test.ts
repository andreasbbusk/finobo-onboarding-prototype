import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it } from 'vitest'

import { AddressSearchField } from '../AddressSearchField'

function render(error?: string) {
  const field = createElement(AddressSearchField, { initialTerm: '', onSelect: () => {}, error })
  return renderToStaticMarkup(
    createElement(QueryClientProvider, { client: new QueryClient() }, field),
  )
}

const input = (markup: string) => /<input[^>]*>/.exec(markup)?.[0] ?? ''

// The control is described by the error or helper in the browser: Base UI's Field links the ids
// after mount, so static markup cannot show it. packages/ui's FormField tests cover that link.
describe('AddressSearchField', () => {
  it('marks the field invalid and shows the error instead of the helper', () => {
    const markup = render('Kunne ikke hente adressedata. Prøv igen.')
    expect(input(markup)).toContain('aria-invalid="true"')
    expect(markup).toMatch(
      /<p[^>]*role="alert"[^>]*>Kunne ikke hente adressedata\. Prøv igen\.<\/p>/,
    )
    expect(markup).not.toContain('onboarding_address_helper')
  })

  it('shows the helper when there is no error', () => {
    const markup = render()
    expect(input(markup)).not.toContain('aria-invalid="')
    expect(markup).toMatch(/<p[^>]*>onboarding_address_helper<\/p>/)
  })
})
