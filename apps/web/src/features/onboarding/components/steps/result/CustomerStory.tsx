import { buttonVariants } from '@finobo/ui'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { kroner } from '../../../lib/result-copy'

const STORY_URL = 'https://finobo.dk/kundehistorier/#Kundecase-thomas-og-anne'

// The figures are Thomas and Anne's, as finobo.dk publishes them; they stay fixed for every result.
const FIGURES = [
  { amount: 600_000, label: m.onboarding_result_story_debt },
  { amount: 30_000, label: m.onboarding_result_story_room },
]

export function CustomerStory() {
  const locale = getLocale()

  return (
    <div className="flex flex-col gap-5">
      <img
        src="/images/thomas-og-anne.webp"
        alt={m.onboarding_result_story_photo_alt()}
        width={712}
        height={600}
        loading="lazy"
        decoding="async"
        className="aspect-[356/300] w-full rounded-2xl object-cover outline outline-1 -outline-offset-1 outline-black/10"
      />
      <div className="flex flex-col gap-5">
        <figure className="flex flex-col gap-2 px-4">
          <p className="text-small text-ink-muted font-semibold">
            {m.onboarding_result_story_kicker()}
          </p>
          {/* The opening mark hangs in the padding so every line starts at the same edge. */}
          <blockquote className="font-heading text-h3 text-foreground text-balance -indent-[0.5em] font-semibold leading-8 tracking-tight">
            {m.onboarding_result_story_quote()}
          </blockquote>
          <figcaption className="text-small text-ink-muted">
            {m.onboarding_result_story_names()}
          </figcaption>
        </figure>
        <ul className="flex flex-col gap-0.5 px-4">
          {FIGURES.map((figure) => (
            <li key={figure.amount} className="text-body text-ink-muted flex items-baseline gap-2">
              <strong className="font-heading text-h4 text-foreground font-bold tabular-nums tracking-tight">
                {kroner(figure.amount, locale)}
              </strong>
              {figure.label()}
            </li>
          ))}
        </ul>
        <a
          href={STORY_URL}
          target="_blank"
          rel="noreferrer"
          className={buttonVariants({ variant: 'link', className: 'mx-4 self-start' })}
        >
          {m.onboarding_result_story_link()}
        </a>
      </div>
    </div>
  )
}
