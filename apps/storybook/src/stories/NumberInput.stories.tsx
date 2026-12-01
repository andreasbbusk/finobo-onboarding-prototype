import { FormField, HelperText, Label, NumberInput } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta<typeof NumberInput> = {
  title: 'Form Primitives / NumberInput',
  component: NumberInput,
  tags: ['autodocs'],
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
A typed number with its unit, for a value read off a document.

- Formats Danish by default (648.000, 1,5) and clamps to \`min\` and \`max\`.
- A whole-number field groups thousands as you type. A decimal field formats on blur.
- \`maxFractionDigits\` allows decimals. Clearing the field reports \`null\`.
- Inside a \`FormField\`, \`Label\` names it and \`HelperText\` describes it.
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
type Story = StoryObj<typeof NumberInput>

function Rate({ initial }: { initial: number | null }) {
  const [value, setValue] = useState(initial)
  return (
    <FormField className="gap-3">
      <div className="flex items-baseline justify-between gap-3">
        <Label className="text-body font-medium">Rente</Label>
        <HelperText>Står i din låneaftale</HelperText>
      </div>
      <NumberInput
        value={value}
        unit="%"
        min={0}
        max={100}
        maxFractionDigits={3}
        onChange={setValue}
      />
    </FormField>
  )
}

export const Default: Story = {
  render: () => <Rate initial={1.5} />,
}

export const Empty: Story = {
  render: () => <Rate initial={null} />,
}

export const Amount: Story = {
  parameters: {
    docs: {
      description: {
        story:
          'A whole amount in kroner. Thousand separators appear while typing, and the caret keeps its place when you edit mid-value.',
      },
    },
  },
  render: function AmountStory() {
    const [value, setValue] = useState<number | null>(1_000_000)
    return (
      <FormField className="gap-3">
        <Label className="text-body font-medium">Restgæld</Label>
        <NumberInput value={value} unit="kr." min={0} max={50_000_000} onChange={setValue} />
      </FormField>
    )
  },
}

export const WithError: Story = {
  parameters: {
    docs: {
      description: {
        story:
          'An `error` from the form, such as a required value left empty. The border turns destructive and the message is tied to the input. A range error, when there is one, goes first.',
      },
    },
  },
  render: function WithErrorStory() {
    const [value, setValue] = useState<number | null>(null)
    return (
      <FormField className="gap-3">
        <Label className="text-body font-medium">Rente</Label>
        <NumberInput
          value={value}
          unit="%"
          min={0}
          max={100}
          maxFractionDigits={3}
          error={value === null ? 'Skriv renten.' : undefined}
          onChange={setValue}
        />
      </FormField>
    )
  },
}
