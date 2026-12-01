import { FormField, Input, Label, Slider } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta<typeof Slider> = {
  title: 'Form Primitives / Slider',
  component: Slider,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Range slider built on Base UI Slider.

- Visual thumb is 20px (matches Switch); the control keeps a 44px touch target.
- Always pair with a visible \`Label\` or \`aria-label\`.
- Compose with \`Input\` when users need both coarse (slider) and precise (typed) control.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Slider>

export const Default: Story = {
  render: () => (
    <FormField className="max-w-md">
      <Label id="slider-default-label">Amount</Label>
      <Slider
        defaultValue={[250000]}
        min={0}
        max={1000000}
        step={10000}
        aria-labelledby="slider-default-label"
      />
    </FormField>
  ),
}

export const WithInputComposition: Story = {
  render: function WithInputCompositionStory() {
    const [value, setValue] = useState(250000)

    return (
      <div className="flex max-w-md flex-col gap-2.5">
        {/* The slider sits outside the FormField: a field has one control, and here it is the input. */}
        <FormField>
          <Label id="slider-composed-label">Remaining debt</Label>
          <Input
            className="tabular-nums"
            inputMode="numeric"
            endAdornment="kr."
            value={value.toLocaleString('da-DK')}
            onChange={(e) => {
              const parsed = Number(e.target.value.replace(/\D/g, ''))
              if (Number.isFinite(parsed)) setValue(parsed)
            }}
          />
        </FormField>
        <Slider
          value={[value]}
          min={0}
          max={1000000}
          step={10000}
          onValueChange={([next]) => setValue(next ?? 0)}
          aria-labelledby="slider-composed-label"
        />
        <div className="text-muted-foreground flex justify-between text-xs tabular-nums">
          <span>0</span>
          <span>1.000.000</span>
        </div>
      </div>
    )
  },
  parameters: {
    docs: {
      description: {
        story: 'Slider + typed input pattern for coarse and precise control.',
      },
    },
  },
}
