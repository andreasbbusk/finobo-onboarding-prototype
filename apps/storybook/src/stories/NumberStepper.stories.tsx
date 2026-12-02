import { NumberStepper } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta<typeof NumberStepper> = {
  title: 'Form Primitives / NumberStepper',
  component: NumberStepper,
  tags: ['autodocs'],
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
A number with minus and plus buttons, for adjusting a value that is roughly right.

- The buttons move to the next step on the grid, so 87 with a step of 5 goes to 85 or 90.
- The value can also be typed. It is clamped to \`min\` and \`max\` when the field loses focus.
- Pass \`placeholder\` for a missing value and \`locale\` for number formatting (Danish by default).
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
type Story = StoryObj<typeof NumberStepper>

function PropertyValue({
  initial,
  placeholder = 'Mangler',
  disabled,
}: {
  initial: number | null
  placeholder?: string
  disabled?: boolean
}) {
  const [value, setValue] = useState(initial)
  return (
    <NumberStepper
      label="Boligens værdi"
      value={value}
      unit="kr."
      min={1}
      max={10_000_000}
      step={50_000}
      placeholder={placeholder}
      decreaseLabel="Sænk værdien"
      increaseLabel="Hæv værdien"
      disabled={disabled}
      onChange={setValue}
    />
  )
}

export const Default: Story = {
  render: () => <PropertyValue initial={3_250_000} />,
}

export const Missing: Story = {
  render: () => <PropertyValue initial={null} />,
}

export const Disabled: Story = {
  render: () => <PropertyValue initial={null} placeholder="Henter…" disabled />,
}
