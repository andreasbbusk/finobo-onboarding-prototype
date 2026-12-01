import { Button, ErrorText, FormField, HelperText, Input, Label } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Form Primitives / FormField',
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Composable form field pattern: **FormField → Label → Input → HelperText / ErrorText**.

FormField is a Base UI \`Field\`. Inside it the label points at the input, and the input is described
by the helper and error text, with no ids to wire by hand. Pass \`invalid\` to mark the input invalid.
Use \`HelperText\` for supplementary guidance and \`ErrorText\` for validation errors.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <FormField className="max-w-sm">
      <Label>Email address</Label>
      <Input type="email" placeholder="you@example.com" />
      <HelperText>We'll never share your email with anyone.</HelperText>
    </FormField>
  ),
}

export const WithError: Story = {
  render: () => (
    <FormField className="max-w-sm" invalid>
      <Label required>Email address</Label>
      <Input type="email" value="not-an-email" readOnly />
      <ErrorText>Please enter a valid email address.</ErrorText>
    </FormField>
  ),
}

export const Required: Story = {
  render: () => (
    <FormField className="max-w-sm">
      <Label required>Full name</Label>
      <Input type="text" placeholder="Your name" />
    </FormField>
  ),
}

export const FullForm: Story = {
  render: () => (
    <form className="flex max-w-sm flex-col gap-5" onSubmit={(e) => e.preventDefault()}>
      <FormField>
        <Label required>First name</Label>
        <Input type="text" placeholder="Ada" />
      </FormField>
      <FormField>
        <Label required>Email address</Label>
        <Input type="email" placeholder="ada@example.com" />
        <HelperText>Used for account communications.</HelperText>
      </FormField>
      <FormField>
        <Label>Company (optional)</Label>
        <Input type="text" placeholder="Acme A/S" />
      </FormField>
      <Button type="submit" variant="primary">
        Create account
      </Button>
    </form>
  ),
}
