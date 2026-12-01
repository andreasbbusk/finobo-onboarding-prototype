import { Button, Label } from '@finobo/ui'
import { Landmark } from 'lucide-react'

import * as m from '~/paraglide/messages.js'

interface SelectedBankProps {
  bank: string
  onChange: () => void
  autoFocus?: boolean
  /** Set while the bank is suggested by the lookup and the customer has not confirmed it. */
  registered?: boolean
}

/** The same card as the address step's chosen address, so a found and a picked bank look alike. */
export function SelectedBank({ bank, onChange, autoFocus, registered }: SelectedBankProps) {
  return (
    <div className="flex flex-col gap-3">
      <Label>{m.onboarding_bank_label()}</Label>
      <div className="bg-card flex items-center gap-3 rounded-2xl px-4 py-3.5">
        <Landmark size={16} strokeWidth={2} className="text-foreground shrink-0" aria-hidden />
        <p className="flex min-w-0 flex-1 flex-col gap-0.5">
          <span className="text-body text-foreground font-semibold text-pretty">{bank}</span>
          {registered ? (
            <span className="text-small text-muted-foreground text-pretty">
              {m.onboarding_bank_registered()}
            </span>
          ) : null}
        </p>
        <Button
          variant="link"
          onClick={onChange}
          autoFocus={autoFocus}
          aria-label={
            registered
              ? m.onboarding_bank_registered_change_label({ bank })
              : m.onboarding_bank_change_label({ bank })
          }
          className="shrink-0"
        >
          {m.onboarding_bank_change()}
        </Button>
      </div>
    </div>
  )
}
