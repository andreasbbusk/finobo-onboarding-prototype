import { goalInputFreeTextMax } from '@finobo/api-contracts/generated/zod'
import { Button, ChoiceChips, FormField, Label, Textarea } from '@finobo/ui'
import { Car, Coins, House, type LucideIcon, PaintRoller, PiggyBank, Wind } from 'lucide-react'

import * as m from '~/paraglide/messages.js'

import { PURPOSE_OPTIONS, type PurposeOption } from '../../../lib/purpose-options'
import { useOnboardingStore } from '../../../onboarding.store'
import { useOnboardingAdvisor, useOnboardingShell } from '../../shell/onboarding-shell-context'
import { StepFooter } from '../../shell/StepFooter'

const PURPOSE_CHIPS: Record<PurposeOption, { label: () => string; Icon: LucideIcon }> = {
  renovation: { label: m.onboarding_purpose_renovation, Icon: PaintRoller },
  investing: { label: m.onboarding_purpose_investing, Icon: PiggyBank },
  room: { label: m.onboarding_purpose_room, Icon: Wind },
  purchase: { label: m.onboarding_purpose_purchase, Icon: Car },
  overview: { label: m.onboarding_purpose_overview, Icon: Coins },
  move: { label: m.onboarding_purpose_move, Icon: House },
}

export function PurposeStep() {
  useOnboardingAdvisor(m.onboarding_advisor_purpose(), 'purpose', {
    split: true,
  })
  const { goNext } = useOnboardingShell()
  const purpose = useOnboardingStore((state) => state.purpose)
  const setPurposeOptions = useOnboardingStore((state) => state.setPurposeOptions)
  const setPurposeNote = useOnboardingStore((state) => state.setPurposeNote)
  const purposeOptions = PURPOSE_OPTIONS.map((value) => {
    const { label, Icon } = PURPOSE_CHIPS[value]
    return { value, label: label(), icon: <Icon size={20} strokeWidth={1.75} aria-hidden /> }
  })

  return (
    <div className="flex flex-1 flex-col gap-6">
      <section className="bg-card flex flex-col gap-6 rounded-2xl p-6">
        <ChoiceChips
          label={m.onboarding_purpose_question()}
          variant="list"
          multiple
          options={purposeOptions}
          value={purpose.options}
          onChange={setPurposeOptions}
        />
        <FormField className="[--field-gap:--spacing(1.5)]">
          <Label className="font-medium">{m.onboarding_purpose_note_label()}</Label>
          <Textarea
            className="min-h-18 p-3"
            placeholder={m.onboarding_purpose_note_placeholder()}
            maxLength={goalInputFreeTextMax}
            value={purpose.note}
            onChange={(event) => setPurposeNote(event.target.value)}
          />
        </FormField>
      </section>
      <StepFooter>
        <Button size="lg" disabled={!goNext} onClick={goNext} className="w-full">
          {m.onboarding_continue()}
        </Button>
      </StepFooter>
    </div>
  )
}
