import { ErrorText, FormField, HelperText, Label, Textarea } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Textarea> = {
  title: 'Form Primitives / Textarea',
  component: Textarea,
  tags: ['autodocs'],
  argTypes: {
    rows: { control: { type: 'number', min: 2, max: 12 } },
  },
  parameters: {
    docs: {
      description: {
        component: `
Multi-line text field. Shares the same visual language as \`Input\` — identical focus ring, border, and error state.

- Pass \`hasError\` to show the red destructive ring.
- Wrap in \`FormField\` for accessible label and error message association.
- Set \`rows\` to control the initial visible height. Avoid making it too small — users should be able to see what they have written.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Textarea>

export const Default: Story = {
  args: {
    placeholder: 'Describe your situation…',
    rows: 4,
    'aria-label': 'Additional information',
  },
}

export const WithValue: Story = {
  args: {
    'aria-label': 'Additional information',
    defaultValue:
      'I have a fixed monthly income and would like a loan to consolidate my existing debt.',
    rows: 4,
  },
}

export const WithError: Story = {
  args: {
    placeholder: 'Describe your situation…',
    rows: 4,
    hasError: true,
    'aria-label': 'Additional information',
  },
  parameters: {
    docs: {
      description: {
        story:
          'Pass hasError to show the destructive ring. Always pair with an error message below via FormField.',
      },
    },
  },
}

export const Disabled: Story = {
  args: {
    placeholder: 'Not available',
    rows: 4,
    disabled: true,
    'aria-label': 'Additional information',
  },
}

export const InFormField: Story = {
  render: () => (
    <FormField>
      <Label>Additional information</Label>
      <Textarea placeholder="Describe your situation…" rows={4} />
      <HelperText>
        Optional — tell us anything that might be relevant to your application.
      </HelperText>
    </FormField>
  ),
  parameters: {
    docs: {
      description: { story: 'Wrap in FormField for accessible label and helper text.' },
    },
  },
}

export const InFormFieldWithError: Story = {
  render: () => (
    <FormField invalid>
      <Label>Message</Label>
      <Textarea rows={3} defaultValue="Too short" />
      <ErrorText>Message must be at least 20 characters.</ErrorText>
    </FormField>
  ),
}
