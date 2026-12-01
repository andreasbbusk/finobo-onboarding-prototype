import { useRef } from 'react'

import { useResultHero } from '../../../hooks/use-result-hero'
import { useOnboardingStore } from '../../../onboarding.store'
import { BeforeAfterCard } from './BeforeAfterCard'
import { BookingCard } from './BookingCard'
import { CustomerStory } from './CustomerStory'
import { ProcessSteps } from './ProcessSteps'
import { ResultHero, ResultHeroSkeleton } from './ResultHero'

export function ResultStep() {
  // The calculation the contact step's Continue waited for, so it is cached by now.
  const { hero, result, request, savings } = useResultHero()
  // Without a request the query is skipped, and a skipped query stays pending for good.
  const calculating = request !== null && savings.isPending
  // Without a figure there is nothing to compare, so the page goes straight to the call.
  const withYou = hero?.kind !== 'figure'
  const declined = useOnboardingStore((state) => state.economicCheck === 'declined')
  const booking = useRef<HTMLDivElement>(null)

  return (
    <div className="flex flex-1 flex-col gap-8 lg:gap-24">
      {/* Desktop keeps the phone's order in one column, with the two cards close so they read as one answer. */}
      <div className="flex flex-col gap-8 lg:gap-4">
        {/* Without a calculation there is no figure to stand behind, so the hero leads to the call. */}
        {/* The hero mounts once it is final, so it takes focus once and never swaps under the reader. */}
        <div className="lg:pb-6">
          {calculating ? (
            <ResultHeroSkeleton />
          ) : (
            <ResultHero
              hero={hero ?? { kind: 'withYou' }}
              onBook={() =>
                booking.current?.scrollIntoView({
                  behavior: window.matchMedia('(prefers-reduced-motion: reduce)').matches
                    ? 'auto'
                    : 'smooth',
                })
              }
            />
          )}
        </div>
        {result && hero?.kind === 'figure' && <BeforeAfterCard result={result} hero={hero} />}
        <div ref={booking} className="scroll-mt-24">
          <BookingCard intro={withYou ? 'withYou' : declined ? 'declined' : 'figure'} />
        </div>
      </div>
      <div className="flex flex-col gap-8 lg:grid lg:grid-cols-[minmax(0,1fr)_minmax(0,23.75rem)] lg:items-start lg:gap-16">
        <ProcessSteps />
        <CustomerStory />
      </div>
    </div>
  )
}
