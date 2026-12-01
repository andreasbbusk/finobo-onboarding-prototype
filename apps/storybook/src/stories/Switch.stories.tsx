import { Label, Switch } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Switch> = {
  title: 'Form Primitives / Switch',
  component: Switch,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Toggle switch built on Base UI Switch.

- Checked (on) uses Action Coral. Unchecked uses an ink-on-cream track — grey weight, Brand 2.0 hue. Not the coral wash (that reads as disabled).
- Semantically equivalent to a checkbox, but communicates immediate effect (no Save needed).
- Always pair with a visible \`Label\`. The label should describe the setting being toggled, not the action (e.g. "Email notifications", not "Enable email notifications").
- Use \`aria-describedby\` when additional context is needed to clarify the setting.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Switch>

export const Default: Story = {
  args: { 'aria-label': 'Example' },
}

export const Checked: Story = {
  args: { defaultChecked: true, 'aria-label': 'Example' },
}

export const Disabled: Story = {
  args: { disabled: true, 'aria-label': 'Example' },
}

export const DisabledChecked: Story = {
  args: { disabled: true, defaultChecked: true, 'aria-label': 'Example' },
}

export const WithLabel: Story = {
  render: () => (
    <div className="flex items-center gap-3">
      <Switch id="notifications" />
      <Label htmlFor="notifications">Email notifications</Label>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Always pair a Switch with a Label. The label should describe the setting, not the action.',
      },
    },
  },
}

export const SettingsList: Story = {
  render: () => (
    <div className="flex max-w-md flex-col gap-4">
      <p className="text-sm font-semibold text-foreground">Notification settings</p>
      {[
        { id: 'sw-email', label: 'Email notifications', defaultChecked: true },
        { id: 'sw-sms', label: 'SMS alerts', defaultChecked: false },
        { id: 'sw-push', label: 'Push notifications', defaultChecked: true },
      ].map(({ id, label, defaultChecked }) => (
        <div key={id} className="flex items-center justify-between">
          <Label htmlFor={id} className="text-sm text-foreground">
            {label}
          </Label>
          <Switch id={id} defaultChecked={defaultChecked} />
        </div>
      ))}
    </div>
  ),
  parameters: {
    docs: {
      description: { story: 'A settings list pattern: label on the left, switch on the right.' },
    },
  },
}
