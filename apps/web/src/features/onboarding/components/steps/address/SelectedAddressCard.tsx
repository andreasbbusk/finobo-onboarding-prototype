import type { AddressSuggestion } from '@finobo/api-contracts/generated/client'
import { Button } from '@finobo/ui'
import { MapPin } from 'lucide-react'

import * as m from '~/paraglide/messages.js'

interface SelectedAddressCardProps {
  address: Pick<AddressSuggestion, 'address' | 'zipCode' | 'city'>
  onChange: () => void
  autoFocus?: boolean
}

export function SelectedAddressCard({ address, onChange, autoFocus }: SelectedAddressCardProps) {
  return (
    <div className="bg-card flex items-center gap-3 rounded-2xl px-4 py-3.5">
      <MapPin size={16} strokeWidth={2} className="text-foreground shrink-0" aria-hidden />
      <p className="ph-no-capture flex min-w-0 flex-1 flex-col gap-0.5">
        <span className="text-body text-foreground font-semibold">{address.address}</span>
        <span className="text-small text-muted-foreground">
          {address.zipCode} {address.city}
        </span>
      </p>
      <Button
        variant="link"
        onClick={onChange}
        autoFocus={autoFocus}
        aria-label={m.onboarding_address_change_label()}
        className="shrink-0"
      >
        {m.onboarding_address_change()}
      </Button>
    </div>
  )
}
