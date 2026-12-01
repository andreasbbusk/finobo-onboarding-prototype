import { createFileRoute, Outlet, useMatches } from '@tanstack/react-router'

import { OnboardingShell } from '~/features/onboarding/components/shell/OnboardingShell'
import { keepLanding } from '~/features/onboarding/lib/landing'
import { requireStepPrerequisites, resolveOnboardingStep } from '~/features/onboarding/lib/steps'
import { getPublicOrigin } from '~/lib/request-origin'
import * as m from '~/paraglide/messages.js'

export const Route = createFileRoute('/onboarding')({
  // The answers live in sessionStorage, so only the browser can restore them and run the guard.
  ssr: false,
  // Still server-rendered under ssr: false, unlike the steps' heads, so link previews and search read these.
  head: () => ({
    meta: [
      { title: m.onboarding_page_title() },
      { name: 'description', content: m.onboarding_page_description() },
      { property: 'og:type', content: 'website' },
      { property: 'og:site_name', content: 'Finobo' },
      { property: 'og:locale', content: 'da_DK' },
      { property: 'og:title', content: m.onboarding_page_title() },
      { property: 'og:description', content: m.onboarding_page_description() },
      // 1200×630 PNG from the Paper file Onboarding, page "OG-billede · PLAT-535". Scrapers need an absolute URL.
      { property: 'og:image', content: `${getPublicOrigin()}/images/og-onboarding.png` },
      { property: 'og:image:type', content: 'image/png' },
      { property: 'og:image:width', content: '1200' },
      { property: 'og:image:height', content: '630' },
      { property: 'og:image:alt', content: m.onboarding_page_title() },
      { name: 'twitter:card', content: 'summary_large_image' },
    ],
  }),
  beforeLoad: ({ location }) => {
    keepLanding(window.location.href)
    requireStepPrerequisites(location.pathname)
  },
  component: OnboardingLayout,
})

function OnboardingLayout() {
  // The rendered step, so the shell swaps in the same commit as the Outlet. Location moves before
  // that commit, and resolvedLocation a commit after it, with the new step mounted in the old shell.
  const pathname = useMatches({ select: (matches) => matches.at(-1)?.pathname ?? '' })
  const resolved = resolveOnboardingStep(pathname)
  // For the type only: the index redirects before render, and an unknown path renders the root's 404.
  if (!resolved) return <Outlet />

  return (
    <OnboardingShell resolved={resolved}>
      <Outlet />
    </OnboardingShell>
  )
}
