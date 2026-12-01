import { normalizeDanishPhone } from '@finobo/api-contracts/shared'
import { riseIn } from '@finobo/ui'
import { useCanGoBack, useNavigate, useRouter, useSearch } from '@tanstack/react-router'
import { AnimatePresence, motion } from 'motion/react'

import { popBack } from '../../../lib/pop-back'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingShell } from '../../shell/onboarding-shell-context'
import { CodeView } from './CodeView'
import { type ContactView, contactSearch } from './contact-view'
import { NameView } from './NameView'
import { PhoneView } from './PhoneView'

/** Name, phone and SMS code as one step. The route's guard keeps `?view=` to a view that can open. */
export function ContactStep() {
  const { view = 'name' } = useSearch({ from: '/onboarding/contact' })
  const navigate = useNavigate({ from: '/onboarding/contact' })
  const router = useRouter()
  const canGoBack = useCanGoBack()
  const { goNext } = useOnboardingShell()
  const phone = useOnboardingStore((state) => state.contact.phone)
  // Forward moves add a history entry and backward moves pop it, so each view has one entry and browser Back walks them.
  const show = (next: ContactView) => void navigate({ search: contactSearch(next) })
  const back = (to: ContactView) => {
    // The old view stays clickable while it fades out, so a double click would pop past the target.
    if ((router.latestLocation.search.view ?? 'name') === to) return
    void popBack(router, canGoBack, () => navigate({ search: contactSearch(to), replace: true }))
  }

  const e164 = normalizeDanishPhone(phone)
  const change = () => back('phone')

  return (
    // Wait mode: the old view fades out before the new one rises in, so two forms never share the step.
    <AnimatePresence mode="wait" initial={false}>
      <motion.div
        key={view}
        className="flex min-h-0 flex-1 flex-col"
        initial="hidden"
        animate="visible"
        exit="exit"
        variants={riseIn}
      >
        {view === 'name' ? (
          <NameView onContinue={() => show('phone')} />
        ) : view === 'phone' ? (
          <PhoneView onBack={() => back('name')} onSent={() => show('code')} />
        ) : (
          <CodeView
            phone={e164}
            mode={{ kind: 'contact', onChangePhone: change }}
            onVerified={() => goNext?.()}
          />
        )}
      </motion.div>
    </AnimatePresence>
  )
}
