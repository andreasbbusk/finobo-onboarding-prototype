import posthog from 'posthog-js'

import { clientEnv } from '~/lib/env'

import { onConsentChanged, readStatisticsDecision } from './cookie-information'
import { PLATFORM_ONBOARDING_FLAG, redirectAssignment, takeRedirectAssignment } from './experiment'
import { registerSuperProperties, startCapturing, stopCapturing } from './posthog-client'

/**
 * Loads PostHog only after statistics consent (PLAT-551). Undecided waits, a decline
 * opts out and clears PostHog's storage, and a later grant opts back in.
 */
let started = false

export function initPostHog(): void {
  // StrictMode runs the root effect twice; one consent listener per page is enough.
  if (started) return
  started = true
  const token = clientEnv.VITE_POSTHOG_PROJECT_TOKEN
  if (!token) return
  // The onboarding route is ssr: false, so its beforeLoad can run after this. Reading the
  // assignment here too keeps it whichever runs first; the route still strips the URL.
  takeRedirectAssignment(window.location.href)

  let initialised = false
  const applyConsent = () => {
    const decision = readStatisticsDecision()
    if (decision === 'undecided') return

    if (decision === 'denied') {
      stopCapturing()
      // No reset() here: it reloads flags, a request after the decline. With
      // opt_out_persistence_by_default the opt-out alone clears PostHog's storage.
      // No stopSessionRecording(): it sets a config flag opting in does not clear. An opted-out
      // recorder sends nothing.
      if (initialised) posthog.opt_out_capturing()
      return
    }

    const wasInitialised = initialised
    // The id and variant v4's server assigned, so both apps count one visitor in one arm (PLAT-549).
    const bootstrap = redirectBootstrap()
    // Each fresh identity on this page gets the exposure: the first init, and a re-grant's reset.
    let exposed = !wasInitialised
    if (!initialised) {
      initialised = true
      posthog.init(token, {
        ...(bootstrap && { bootstrap }),
        api_host: clientEnv.VITE_POSTHOG_HOST ?? 'https://d.finobo.dk',
        ui_host: 'https://eu.posthog.com',
        defaults: '2026-01-30',
        autocapture: true,
        capture_heatmaps: true,
        capture_pageview: 'history_change',
        capture_pageleave: true,
        capture_exceptions: true,
        disable_session_recording: false,
        session_recording: {
          maskAllInputs: true,
          // Personal data the app renders as text, such as a name or an address, carries the
          // ph-no-capture class, which autocapture skips. Replay masks its text instead of
          // blocking it (posthog-js's default), so the layout stays readable.
          maskTextSelector: '.ph-no-capture',
          blockClass: 'rr-block',
        },
        persistence: 'localStorage+cookie',
        // An opt-out also removes PostHog's cookie and localStorage entry.
        opt_out_persistence_by_default: true,
        person_profiles: 'identified_only',
        debug: import.meta.env.DEV,
        // Runs before the initial pageview, so that event carries the super properties too.
        loaded: () => registerSuperProperties(),
      })
    }
    if (posthog.has_opted_out_capturing()) {
      // A re-grant on this page starts a fresh identity, as the SDK documents (reset, then
      // opt in). A visitor v4 assigned keeps v4's id, or their exposure and their lead would
      // land on two people. reset() clears super properties, so they go back on.
      if (wasInitialised) {
        posthog.reset(bootstrap ? { resetDeviceID: true, bootstrap } : true)
        registerSuperProperties()
        exposed = true
      }
      posthog.opt_in_capturing({ captureEventName: false })
      // Opting in sends the landing pageview only once per page load; a re-grant needs its own.
      if (wasInitialised) posthog.capture('$pageview', { title: document.title })
    }
    startCapturing()
    // Reading the flag sends the Experiment's exposure, $feature_flag_called. Read straight after
    // init or reset it returns the bootstrapped variant, before PostHog's own flag request answers.
    if (exposed && bootstrap) posthog.getFeatureFlag(PLATFORM_ONBOARDING_FLAG)
  }

  applyConsent()
  onConsentChanged(applyConsent)
}

function redirectBootstrap() {
  const assignment = redirectAssignment()
  return (
    assignment && {
      distinctID: assignment.distinctId,
      featureFlags: { [PLATFORM_ONBOARDING_FLAG]: assignment.variant },
    }
  )
}
