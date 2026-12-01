import { Checkbox, Label } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Checkbox> = {
  title: 'Form Primitives / Checkbox',
  component: Checkbox,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Accessible checkbox built on Base UI.

- Checked state uses the primary (green) colour — consistent with the "green = yes" brand rule.
- Supports \`indeterminate\` state for "select all" patterns.
- Minimum touch target 44 × 44 px — pair with a \`Label\` that expands the click area.
- Always associate a visible label via \`<Label htmlFor>\` or \`aria-label\`.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Checkbox>

export const Default: Story = {
  args: { 'aria-label': 'Example' },
}

export const Checked: Story = {
  args: { defaultChecked: true, 'aria-label': 'Example' },
}

export const Indeterminate: Story = {
  args: { indeterminate: true, 'aria-label': 'Select all' },
  parameters: {
    docs: {
      description: {
        story:
          "Use the indeterminate state for 'select all' checkboxes when only some children are selected.",
      },
    },
  },
}

export const Disabled: Story = {
  args: { disabled: true, 'aria-label': 'Example' },
}

export const DisabledChecked: Story = {
  args: { disabled: true, defaultChecked: true, 'aria-label': 'Example' },
}

export const WithLabel: Story = {
  render: () => (
    <div className="flex items-center gap-2">
      <Checkbox id="terms" />
      <Label htmlFor="terms">I accept the terms and conditions</Label>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Always pair a Checkbox with a Label. The label expands the click target and satisfies accessibility requirements.',
      },
    },
  },
}

export const CheckboxGroup: Story = {
  render: () => (
    <fieldset className="flex flex-col gap-3 border-none p-0">
      <legend className="mb-2 text-sm font-medium text-foreground">Notification preferences</legend>
      {[
        { id: 'email', label: 'Email' },
        { id: 'sms', label: 'SMS' },
        { id: 'push', label: 'Push notification' },
      ].map(({ id, label }) => (
        <div key={id} className="flex items-center gap-2">
          <Checkbox id={id} />
          <Label htmlFor={id}>{label}</Label>
        </div>
      ))}
    </fieldset>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Group related checkboxes inside a <fieldset> with a <legend> for screen-reader context.',
      },
    },
  },
}
