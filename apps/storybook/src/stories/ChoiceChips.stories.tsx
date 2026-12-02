import { ChoiceChips } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import {
  Building2,
  CreditCard,
  Gift,
  House,
  Landmark,
  Layers,
  type LucideIcon,
  PaintRoller,
  TreePine,
  TrendingDown,
  Warehouse,
  Wind,
} from 'lucide-react'
import { useState } from 'react'

const withIcons = (options: { value: string; label: string; Icon: LucideIcon }[]) =>
  options.map(({ Icon, ...option }) => ({
    ...option,
    icon: <Icon size={20} strokeWidth={1.75} aria-hidden />,
  }))

const OPTIONS = withIcons([
  { value: 'house', label: 'Villa', Icon: House },
  { value: 'apartment', label: 'Ejerlejlighed', Icon: Building2 },
  { value: 'terraced', label: 'Rækkehus', Icon: Warehouse },
  { value: 'holiday', label: 'Fritidsbolig', Icon: TreePine },
])

const GOALS = withIcons([
  { value: 'renovate', label: 'Renovere eller forny boligen', Icon: PaintRoller },
  { value: 'consolidate', label: 'Samle lånene og få ro', Icon: Layers },
  { value: 'bank', label: 'En bank, der passer til dig', Icon: Landmark },
  { value: 'room', label: 'Mere luft hver måned', Icon: Wind },
  { value: 'debt-free', label: 'Gældfri hurtigere', Icon: TrendingDown },
  { value: 'treat', label: 'Noget, du har glædet dig til', Icon: Gift },
])

const meta: Meta<typeof ChoiceChips> = {
  title: 'Form Primitives / ChoiceChips',
  component: ChoiceChips,
  tags: ['autodocs'],
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
A small set of options to pick one from.

- \`variant="chips"\` (default) sits two per row. \`variant="list"\` gives each option a full row with a check on the right, for longer labels.
- \`multiple\` turns the options into checkboxes: \`value\` is then an array, and \`onChange\` gets the new array.

- It is a radio group: arrows move between options, Space picks.
- Renders a \`fieldset\`: \`label\` becomes its legend, and \`description\` is read after it.
        `,
      },
    },
  },
  decorators: [
    (Story) => (
      <div className="w-full max-w-sm">
        <Story />
      </div>
    ),
  ],
}

export default meta
type Story = StoryObj<typeof ChoiceChips>

function PropertyType({ initial }: { initial: string | null }) {
  const [value, setValue] = useState(initial)
  return (
    <ChoiceChips
      label="Boligtype"
      description="Fundet i BBR. Ret den, hvis den er forkert."
      options={OPTIONS}
      value={value}
      onChange={setValue}
    />
  )
}

export const Default: Story = {
  render: () => <PropertyType initial="house" />,
}

export const NoneChosen: Story = {
  render: () => <PropertyType initial={null} />,
}

export const WithError: Story = {
  parameters: {
    docs: {
      description: {
        story:
          'A required choice left empty after the form tried to submit. Every option takes the destructive border and the message is read with the group. Picking one is up to the form, which clears the error.',
      },
    },
  },
  render: function WithErrorStory() {
    const [value, setValue] = useState<string | null>(null)
    return (
      <ChoiceChips
        label="Boligtype"
        options={OPTIONS}
        value={value}
        error={value ? undefined : 'Vælg en boligtype.'}
        onChange={setValue}
      />
    )
  },
}

export const List: Story = {
  render: function ListStory() {
    const [value, setValue] = useState<string[]>(['consolidate', 'room'])
    return (
      <ChoiceChips
        label="Hvad drømmer du om at opnå?"
        description="Vælg alle, der passer."
        variant="list"
        multiple
        options={GOALS}
        value={value}
        onChange={setValue}
      />
    )
  },
}

export const Tiles: Story = {
  render: function TilesStory() {
    const [value, setValue] = useState<string | null>(null)
    return (
      <ChoiceChips
        label="Hvilken slags lån er det?"
        variant="tiles"
        options={withIcons([
          { value: 'realkredit', label: 'Realkredit', Icon: House },
          { value: 'banklaan', label: 'Banklån', Icon: Landmark },
          { value: 'other', label: 'Andre lån', Icon: CreditCard },
        ]).map((option) => ({ ...option, disabled: option.value === 'banklaan' }))}
        value={value}
        onChange={setValue}
      />
    )
  },
}
