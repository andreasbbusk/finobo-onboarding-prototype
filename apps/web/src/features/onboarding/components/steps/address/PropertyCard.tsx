import { calculateRefinancingRequestPropertyValueMax } from '@finobo/api-contracts/generated/zod'
import type { EnrichedProperty } from '@finobo/api-contracts/generated/client'
import { ChoiceChips, NumberStepper } from '@finobo/ui'
import { Building2, House, type LucideIcon, TreePine, Warehouse } from 'lucide-react'

import * as m from '~/paraglide/messages.js'
import { getLocale } from '~/paraglide/runtime.js'

import { PROPERTY_TYPES, type PropertyType } from '../../../onboarding.queries'

// shortcut: the contract has no size limit, so this cap keeps the field readable until PLAT-753 adds one.
const SIZE = { step: 5, min: 1, max: 99_999 }
const VALUE = { step: 50_000, min: 1, max: calculateRefinancingRequestPropertyValueMax }

const TYPE_CHIPS: Record<PropertyType, { label: () => string; Icon: LucideIcon }> = {
  Villa: { label: m.onboarding_property_type_house, Icon: House },
  Ejerlejlighed: { label: m.onboarding_property_type_apartment, Icon: Building2 },
  Rækkehus: { label: m.onboarding_property_type_terraced, Icon: Warehouse },
  Fritidsbolig: { label: m.onboarding_property_type_holiday, Icon: TreePine },
}

interface PropertyCardProps {
  property: EnrichedProperty
  typeFound: boolean
  onChange: (patch: Partial<EnrichedProperty>) => void
  /** After a continue with gaps: says what is missing on each empty field. */
  showMissing: boolean
}

export function PropertyCard({ property, typeFound, onChange, showMissing }: PropertyCardProps) {
  const typeOptions = PROPERTY_TYPES.map((value) => {
    const { label, Icon } = TYPE_CHIPS[value]
    return { value, label: label(), icon: <Icon size={20} strokeWidth={1.75} aria-hidden /> }
  })

  return (
    <section className="bg-card flex flex-col gap-3 rounded-2xl p-6 lg:gap-6">
      <h3 className="font-heading text-h5 text-foreground font-bold">
        {m.onboarding_property_title()}
      </h3>
      <ChoiceChips
        label={m.onboarding_property_type_label()}
        description={
          typeFound ? m.onboarding_property_type_source() : m.onboarding_property_type_missing()
        }
        options={typeOptions}
        value={property.propertyType}
        error={
          showMissing && property.propertyType === null
            ? m.onboarding_property_type_required()
            : undefined
        }
        onChange={(propertyType) => onChange({ propertyType })}
      />
      <div className="flex flex-col gap-3">
        <NumberStepper
          label={m.onboarding_property_size_label()}
          value={property.squareMeters}
          error={
            showMissing && property.squareMeters === null
              ? m.onboarding_property_size_required()
              : undefined
          }
          unit={m.onboarding_property_size_unit()}
          {...SIZE}
          placeholder={m.onboarding_property_missing()}
          decreaseLabel={m.onboarding_property_size_decrease()}
          increaseLabel={m.onboarding_property_size_increase()}
          locale={getLocale()}
          onChange={(squareMeters) => onChange({ squareMeters })}
        />
        <NumberStepper
          label={m.onboarding_property_value_label()}
          value={property.estimatedValue}
          error={
            showMissing && property.estimatedValue === null
              ? m.onboarding_property_value_required()
              : undefined
          }
          unit={m.onboarding_property_value_unit()}
          {...VALUE}
          placeholder={m.onboarding_property_missing()}
          decreaseLabel={m.onboarding_property_value_decrease()}
          increaseLabel={m.onboarding_property_value_increase()}
          locale={getLocale()}
          onChange={(estimatedValue) => onChange({ estimatedValue })}
        />
      </div>
    </section>
  )
}
