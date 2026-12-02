import { Button, PENDING_DELAY_MS, PENDING_MIN_SHOWN_MS } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta<typeof Button> = {
  title: 'Form Primitives / Button',
  component: Button,
  tags: ['autodocs'],
  argTypes: {
    variant: {
      control: 'select',
      options: ['primary', 'destructive', 'secondary', 'outline', 'link'],
    },
    size: {
      control: 'select',
      options: ['sm', 'md', 'lg', 'icon'],
    },
  },
  parameters: {
    docs: {
      description: {
        component: `
Pill-shaped button following Finobo brand rules.

**Brand rules:**
- \`primary\` (Action Coral) is the default CTA — one coral action per interactive view.
- Text on a primary button must always be white. Dark text on coral is forbidden.
- \`destructive\` is danger actions, never coral. It is an outline with a red label, never a solid red fill — the same shape as a destructive Alert.
- \`link\` is an ink text action with an underline that is always on, since touch has no hover. It keeps the 44px touch height but no side padding.
- Buttons have no drop shadow, and no visible border except on \`destructive\` and \`outline\`.
- Minimum touch target: 44px height.

**Hover / active contrast:**
Coral darkens on hover. Ink lightens on hover (a dark fill has no room to darken and stay visible). Press still darkens past rest. White text stays ≥4.5:1 in every state. Do not fade with opacity — that reads as disabled.

**Press feedback:**
The shaped variants (\`primary\`, \`destructive\`, \`secondary\`, \`outline\`) shrink to 96% while pressed and spring back on release, so a tap answers the moment the finger lands. \`link\` only darkens. Reduced motion keeps every button still.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Button>

export const Primary: Story = {
  args: { children: 'Get started', variant: 'primary' },
}

export const Destructive: Story = {
  args: { children: 'Delete account', variant: 'destructive' },
  parameters: {
    docs: {
      description: {
        story:
          'Destructive actions. An outline with a red label — the fill stays white so it never competes with the coral CTA. Never coral. The focus ring stays ink, as everywhere else.',
      },
    },
  },
}

export const Secondary: Story = {
  args: { children: 'Learn more', variant: 'secondary' },
}

export const Outline: Story = {
  args: { children: 'Cancel', variant: 'outline' },
}

export const Link: Story = {
  args: { children: 'View details', variant: 'link' },
}

export const Small: Story = {
  args: { children: 'Save', variant: 'primary', size: 'sm' },
}

export const Large: Story = {
  args: { children: 'Apply now', variant: 'primary', size: 'lg' },
}

export const Disabled: Story = {
  args: { children: 'Get started', variant: 'primary', disabled: true },
}

function FakeRequest({ ms, variant }: { ms: number; variant: 'primary' | 'outline' }) {
  const [pending, setPending] = useState(false)
  return (
    <Button
      variant={variant}
      pending={pending}
      pendingLabel="Gemmer"
      onClick={() => {
        setPending(true)
        setTimeout(() => setPending(false), ms)
      }}
    >
      {`Gem (${ms} ms)`}
    </Button>
  )
}

export const Pending: Story = {
  render: () => (
    <div className="flex flex-col items-start gap-3 p-4">
      {[PENDING_DELAY_MS / 2, PENDING_DELAY_MS + 50, 2000].map((ms) => (
        <div key={ms} className="flex gap-3">
          <FakeRequest ms={ms} variant="primary" />
          <FakeRequest ms={ms} variant="outline" />
        </div>
      ))}
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: `Click to fake a request of each length. Under ${PENDING_DELAY_MS} ms nothing shows. Past ${PENDING_DELAY_MS} ms the spinner slot grows in and the label slides aside, and once shown it stays at least ${PENDING_MIN_SHOWN_MS} ms, so a call that ends just past the delay does not flash it. The button is disabled and \`aria-busy\` only while \`pending\` is true.`,
      },
    },
  },
}

export const AllVariants: Story = {
  render: () => (
    <div className="flex flex-wrap gap-3 p-4">
      <Button variant="primary">Primary</Button>
      <Button variant="secondary">Secondary</Button>
      <Button variant="destructive">Destructive</Button>
      <Button variant="outline">Outline</Button>
      <Button variant="link">Link</Button>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'All five variants side by side.',
      },
    },
  },
}

export const DoAndDont: Story = {
  render: () => (
    <div className="flex flex-col gap-6 p-4">
      <div>
        <p className="mb-2 text-sm font-semibold text-success">✓ Do</p>
        <Button variant="primary">Save changes</Button>
        <p className="mt-1 text-xs text-muted-foreground">White text on Action Coral — correct</p>
      </div>
      <div>
        <p className="mb-2 text-sm font-semibold text-destructive">✗ Don't</p>
        {/* Intentionally wrong — shown only to illustrate what NOT to do */}
        <button
          type="button"
          className="rounded-pill bg-primary px-6 py-2.5 text-sm text-foreground opacity-60"
          aria-label="Wrong example — do not copy"
        >
          Save changes
        </button>
        <p className="mt-1 text-xs text-destructive">
          Dark text on coral — forbidden by brand rules
        </p>
      </div>
    </div>
  ),
  parameters: {
    a11y: { test: 'off' },
    docs: {
      description: { story: 'Brand rule: primary (Action Coral) buttons always have white text.' },
    },
  },
}
