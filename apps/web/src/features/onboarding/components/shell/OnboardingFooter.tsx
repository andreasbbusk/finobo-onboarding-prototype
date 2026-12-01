import { buttonVariants } from '@finobo/ui'
import { ArrowRight } from 'lucide-react'
import { useEffect, useRef } from 'react'

import * as m from '~/paraglide/messages.js'

// Trustpilot sizes its iframe from data-style-height; the same value holds the space before it loads.
const TRUSTPILOT_HEIGHT = '150px'
const TRUSTPILOT_URL = 'https://dk.trustpilot.com/review/finobo.dk'
const TRUSTPILOT_SCRIPT_SRC =
  'https://widget.trustpilot.com/bootstrap/v5/tp.widget.bootstrap.min.js'
const PRIVACY_POLICY_URL = 'https://finobo.dk/privatlivspolitik/'
const COMPANY_CVR = 'CVR 40567364'
const COMPANY_ADDRESS = 'Marselis Boulevard 1B, 8000 Aarhus C'

/**
 * Pitch, Trustpilot proof and the legal lines, under every onboarding step.
 *
 * shortcut: the content is static until it is wired. Cookiepolitik and Cookie-indstillinger
 * are left out until finobo.dk has a cookie policy page and the consent banner (PLAT-517) lands.
 */
export function OnboardingFooter({ wide = false }: { wide?: boolean }) {
  // A wide step and the footer under it share their edges.
  const max = wide ? 'lg:max-w-236' : 'lg:max-w-5xl'
  return (
    <footer className="bg-surface border-control border-t">
      <div
        className={`mx-auto flex w-full max-w-2xl flex-col gap-5 px-4 pb-8 pt-10 sm:px-6 lg:grid ${max} lg:grid-cols-[minmax(0,1fr)_minmax(0,var(--container-md))] lg:items-center lg:gap-16 lg:px-8 lg:py-16`}
      >
        <div className="flex flex-col gap-3">
          <h2 className="font-heading text-h3 text-foreground lg:text-h2 text-balance font-extrabold leading-7 tracking-tight lg:leading-9">
            {m.onboarding_footer_pitch_title()}
          </h2>
          <p className="text-body text-ink-muted lg:text-h5 text-pretty lg:leading-7">
            {m.onboarding_footer_pitch_body()}
          </p>
        </div>
        <TrustpilotCard />
      </div>

      {/* Keeps the last line clear of iOS Safari's collapsed toolbar, which takes the first tap near the bottom edge. */}
      <div className="bg-secondary text-secondary-foreground">
        <div
          className={`mx-auto flex w-full max-w-2xl flex-col gap-5 px-4 pb-[calc(2.5rem+env(safe-area-inset-bottom))] pt-4 sm:px-6 sm:pb-10 ${max} lg:gap-7 lg:px-8 lg:pb-14 lg:pt-9`}
        >
          <div className="flex flex-col gap-2 lg:flex-row-reverse lg:items-start lg:justify-between lg:gap-12">
            <a
              href={PRIVACY_POLICY_URL}
              target="_blank"
              rel="noopener noreferrer"
              className={buttonVariants({ variant: 'link', className: 'self-start text-inherit' })}
            >
              {m.onboarding_footer_privacy()}
            </a>
            <div className="text-small flex flex-col gap-1">
              <p className="font-semibold">
                {m.onboarding_footer_copyright({ year: new Date().getFullYear() })}
              </p>
              <p className="text-secondary-foreground/70 tabular-nums">{COMPANY_CVR}</p>
              <p className="text-secondary-foreground/70">{COMPANY_ADDRESS}</p>
            </div>
          </div>
          <div className="border-secondary-foreground/15 border-t pt-5 lg:pt-6">
            <p className="text-caption text-secondary-foreground/60 text-pretty lg:max-w-180">
              {m.onboarding_footer_disclaimer()}
            </p>
          </div>
        </div>
      </div>
    </footer>
  )
}

/** Trustpilot's own Mini TrustBox, which draws the score, stars and mark itself. */
function TrustpilotCard() {
  const widgetRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    // On first load the bootstrap finds every .trustpilot-widget itself; after a client-side
    // navigation it has already run, so the new element is handed to it directly.
    if (window.Trustpilot && widgetRef.current) {
      window.Trustpilot.loadFromElement(widgetRef.current, true)
    } else if (!document.querySelector(`script[src="${TRUSTPILOT_SCRIPT_SRC}"]`)) {
      const script = document.createElement('script')
      script.src = TRUSTPILOT_SCRIPT_SRC
      script.async = true
      document.body.appendChild(script)
    }
  }, [])

  return (
    <div className="flex flex-col gap-3">
      {/* shortcut: the bootstrap sets a tp_session cookie before any consent; gate it once the consent banner (PLAT-517) lands. */}
      <div
        ref={widgetRef}
        className="trustpilot-widget"
        style={{ height: TRUSTPILOT_HEIGHT }}
        data-locale="da-DK"
        data-template-id="53aa8807dec7e10d38f59f32"
        data-businessunit-id="63071c25200bd639e850b711"
        data-style-height={TRUSTPILOT_HEIGHT}
        data-style-width="100%"
        data-token="f817b0c5-0958-487f-9d4a-6a86d65287eb"
      />
      <a
        href={TRUSTPILOT_URL}
        target="_blank"
        rel="noopener noreferrer"
        className={buttonVariants({ variant: 'link', className: 'gap-1.5 self-center' })}
      >
        {m.onboarding_footer_trustpilot_link()}
        <ArrowRight aria-hidden="true" className="size-4.5" />
      </a>
    </div>
  )
}

declare global {
  interface Window {
    // Trustpilot's bootstrap reads `this.Modules`, so call it as a method, never detached.
    Trustpilot?: { loadFromElement: (element: HTMLElement, reload?: boolean) => void }
  }
}
