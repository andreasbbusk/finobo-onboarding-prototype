import { Label, RadioGroup, RadioGroupItem } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof RadioGroup> = {
  title: 'Form Primitives / RadioGroup',
  component: RadioGroup,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Accessible radio button group built on Base UI.

- Arrow keys move between options; Space selects. Tab moves in/out of the group.
- Always wrap in a \`<fieldset>\` with a \`<legend>\` so screen readers announce the group question.
- Selected state uses the primary (green) colour — consistent with the "green = yes" brand rule.
- Use \`orientation="horizontal"\` for 2–3 short options (e.g. Yes / No).
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof RadioGroup>

export const Default: Story = {
  render: () => (
    <fieldset className="border-none p-0">
      <legend className="mb-3 text-sm font-medium text-foreground">Repayment period</legend>
      <RadioGroup defaultValue="12">
        {[
          { value: '6', label: '6 months' },
          { value: '12', label: '12 months' },
          { value: '24', label: '24 months' },
          { value: '36', label: '36 months' },
        ].map(({ value, label }) => (
          <div key={value} className="flex items-center gap-2">
            <RadioGroupItem value={value} id={`period-${value}`} />
            <Label htmlFor={`period-${value}`}>{label}</Label>
          </div>
        ))}
      </RadioGroup>
    </fieldset>
  ),
}

export const Horizontal: Story = {
  render: () => (
    <fieldset className="border-none p-0">
      <legend className="mb-3 text-sm font-medium text-foreground">
        Are you a Finobo customer?
      </legend>
      <RadioGroup defaultValue="yes" orientation="horizontal" className="flex gap-6">
        <div className="flex items-center gap-2">
          <RadioGroupItem value="yes" id="customer-yes" />
          <Label htmlFor="customer-yes">Yes</Label>
        </div>
        <div className="flex items-center gap-2">
          <RadioGroupItem value="no" id="customer-no" />
          <Label htmlFor="customer-no">No</Label>
        </div>
      </RadioGroup>
    </fieldset>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Use horizontal layout for short, mutually exclusive options like Yes / No.',
      },
    },
  },
}

export const Disabled: Story = {
  render: () => (
    <fieldset className="border-none p-0">
      <legend className="mb-3 text-sm font-medium text-foreground">Loan type</legend>
      <RadioGroup defaultValue="personal" disabled>
        {[
          { value: 'personal', label: 'Personal loan' },
          { value: 'car', label: 'Car loan' },
          { value: 'home', label: 'Home improvement loan' },
        ].map(({ value, label }) => (
          <div key={value} className="flex items-center gap-2">
            <RadioGroupItem value={value} id={`loan-${value}`} />
            <Label htmlFor={`loan-${value}`}>{label}</Label>
          </div>
        ))}
      </RadioGroup>
    </fieldset>
  ),
}
