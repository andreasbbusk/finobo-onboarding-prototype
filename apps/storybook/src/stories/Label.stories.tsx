import { Checkbox, Input, Label } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Label> = {
  title: 'Form Primitives / Label',
  component: Label,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Form label built on Base UI Label. Clicking the label focuses its associated control.

- Pass \`required\` to append a red asterisk — visually marks mandatory fields without duplicating the word "required" in the label text.
- Always set \`htmlFor\` matching the control's \`id\`, or wrap the control as a child of \`Label\`.
- For complex form layouts, prefer the \`FormField\` component which wires Label, helper text, and error text together.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Label>

export const Default: Story = {
  args: { children: 'Email address' },
}

export const Required: Story = {
  args: { children: 'Email address', required: true },
  parameters: {
    docs: {
      description: {
        story:
          "The red asterisk signals a required field. Screen readers announce it as 'required'.",
      },
    },
  },
}

export const WithInput: Story = {
  render: () => (
    <div className="flex flex-col gap-2.5">
      <Label htmlFor="email-label-demo">Email address</Label>
      <Input id="email-label-demo" type="email" placeholder="you@finobo.dk" />
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Associate a Label with an Input via matching htmlFor / id. Clicking the label focuses the field.',
      },
    },
  },
}

export const RequiredWithInput: Story = {
  render: () => (
    <div className="flex flex-col gap-2.5">
      <Label htmlFor="name-required" required>
        Full name
      </Label>
      <Input id="name-required" placeholder="Jane Doe" />
    </div>
  ),
}

export const WithCheckbox: Story = {
  render: () => (
    <div className="flex items-center gap-2">
      <Checkbox id="newsletter" />
      <Label htmlFor="newsletter">Subscribe to newsletter</Label>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Labels expand the click target for checkboxes and radios — always pair them.',
      },
    },
  },
}
