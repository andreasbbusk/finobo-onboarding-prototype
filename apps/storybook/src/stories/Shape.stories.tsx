import type { Meta, StoryObj } from '@storybook/react-vite'
import type { ReactNode } from 'react'

const meta: Meta = {
  title: 'Foundations / Shape',
  parameters: {
    docs: {
      description: {
        component: `
Radius, elevation and touch target. Spacing, sizing, and radius use Tailwind's
default 4px scale. The only extra radius token is \`rounded-pill\`. Do not remap
theme keys; pick the nearest step; no arbitrary px. Layout rules:
\`docs/design/layout.md\`.

| Surface | Class | Size |
|---|---|---|
| Checkbox, tooltip, tight chip | \`rounded-md\` | 6px |
| Nested panel / suggestion list | \`rounded-xl\` | 12px |
| Field, card, overlay, dialog, alert, empty state | \`rounded-2xl\` | 16px |
| Button, badge, radio, switch, avatar | \`rounded-pill\` | full |

No \`rounded-none\` on product surfaces. \`rounded-lg\` (8px) is not a field or a
card. Use \`rounded-pill\`, not \`rounded-full\`. Two shadows only, both soft and
ink-tinted. 44px (\`--spacing-touch\`) is the minimum interactive target.

Nested corners: when the gap is under 24px, outer radius = inner radius +
padding. \`rounded-2xl\` + \`p-1\` → inner \`rounded-xl\`. At 24px or more
(\`p-6\`, \`p-8\`) the layers are independent — both stay \`rounded-2xl\`. Never
\`rounded-[20px]\`.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

const RADII = [
  {
    name: 'Field',
    token: 'rounded-2xl',
    value: '16px',
    className: 'rounded-2xl border border-border bg-card',
  },
  {
    name: 'Card',
    token: 'rounded-2xl',
    value: '16px',
    className: 'rounded-2xl bg-card shadow-card',
  },
  {
    name: 'Button, chip',
    token: 'rounded-pill',
    value: '9999px',
    className: 'rounded-pill bg-primary',
  },
]

function ExamplePanel({
  title,
  tone,
  children,
}: {
  title: string
  tone: 'do' | 'dont'
  children: ReactNode
}) {
  const isDo = tone === 'do'
  return (
    <div
      className={
        isDo
          ? 'border-success bg-success/10 rounded-2xl border p-6'
          : 'border-destructive bg-destructive/10 rounded-2xl border p-6'
      }
    >
      <p className={`mb-4 text-sm font-semibold ${isDo ? 'text-success' : 'text-destructive'}`}>
        {isDo ? '✓ Do' : "✗ Don't"}
      </p>
      {children}
      <p className={`mt-4 text-xs ${isDo ? 'text-muted-foreground' : 'text-destructive'}`}>
        {title}
      </p>
    </div>
  )
}

function StackedCards({ innerClassName }: { innerClassName: string }) {
  return (
    <div className="rounded-2xl border border-border bg-card p-1 shadow-card" aria-hidden>
      <div className={`h-24 border border-border bg-card ${innerClassName}`} />
    </div>
  )
}

export const Radius: Story = {
  parameters: {
    docs: {
      description: {
        story:
          'Field and card share rounded-2xl. Nested cards follow outer = inner + padding when the gap is under 24px.',
      },
    },
  },
  render: () => (
    <div className="bg-card m-6 flex flex-col gap-10 rounded-2xl p-6">
      <div className="grid gap-6 sm:grid-cols-3">
        {RADII.map((r) => (
          <div key={r.name} className="flex flex-col gap-3">
            <div className={`h-28 w-full ${r.className}`} />
            <div className="flex items-baseline justify-between">
              <p className="text-sm font-semibold text-foreground">{r.name}</p>
              <p className="text-xs text-muted-foreground">{r.value}</p>
            </div>
            <p className="font-mono text-xs text-muted-foreground">{r.token}</p>
          </div>
        ))}
      </div>

      <section className="flex flex-col gap-4">
        <p className="font-mono text-sm font-semibold text-foreground">outer = inner + padding</p>
        <div className="grid gap-6 sm:grid-cols-2">
          <ExamplePanel title="Inner panel is 12px (16 − 4)." tone="do">
            <StackedCards innerClassName="rounded-xl" />
            <p className="mt-3 font-mono text-xs text-muted-foreground">
              rounded-2xl p-1 → rounded-xl
            </p>
          </ExamplePanel>
          <ExamplePanel
            title="Same 16px on both cards. Inner corners break the outer curve."
            tone="dont"
          >
            <StackedCards innerClassName="rounded-2xl" />
            <p className="mt-3 font-mono text-xs text-destructive">
              rounded-2xl inside rounded-2xl
            </p>
          </ExamplePanel>
        </div>
      </section>
    </div>
  ),
}

export const Elevation: Story = {
  render: () => (
    <div className="grid gap-6 p-6 sm:grid-cols-2">
      <div className="flex flex-col gap-3">
        <div className="bg-card h-24 w-full rounded-2xl shadow-sm" />
        <p className="text-sm font-semibold text-foreground">Resting</p>
        <p className="text-xs text-muted-foreground">
          <span className="font-mono">--shadow-sm</span> · 0 1px 4px ink 6%
        </p>
      </div>
      <div className="flex flex-col gap-3">
        <div className="bg-card h-24 w-full rounded-2xl shadow-card" />
        <p className="text-sm font-semibold text-foreground">Card</p>
        <p className="text-xs text-muted-foreground">
          <span className="font-mono">--shadow-card</span> · 0 4px 20px ink 8%
        </p>
      </div>
    </div>
  ),
}

export const TouchTarget: Story = {
  render: () => (
    <div className="flex flex-col gap-4 p-6">
      <div className="bg-card flex items-center gap-4 rounded-2xl p-6 shadow-card">
        <div className="border-border flex size-touch shrink-0 items-center justify-center rounded-pill border border-dashed">
          <div className="bg-foreground size-5 rounded-pill" />
        </div>
        <div className="flex flex-col gap-1">
          <p className="text-sm font-semibold text-foreground">44px minimum</p>
          <p className="text-xs text-muted-foreground">
            <span className="font-mono">--spacing-touch</span>. The dashed ring is the target; the
            filled dot is all the user sees.
          </p>
        </div>
      </div>
    </div>
  ),
}

export const DoAndDont: Story = {
  render: () => (
    // The 10% tint panels only clear 4.5:1 over white — on a tinted page they
    // composite to ~4.4:1. Pin them to a white surface rather than inheriting
    // whatever the page background happens to be.
    <div className="bg-card m-6 grid gap-6 rounded-2xl p-6 sm:grid-cols-2">
      <div className="border-success bg-success/10 rounded-2xl border p-6">
        <p className="text-success mb-3 text-sm font-semibold">✓ Do</p>
        <div className="bg-card h-20 w-full rounded-2xl shadow-card" />
        <p className="mt-3 text-xs text-muted-foreground">16px card, soft ink shadow.</p>
      </div>
      <div className="border-destructive bg-destructive/10 rounded-2xl border p-6">
        <p className="text-destructive mb-3 text-sm font-semibold">✗ Don't</p>
        <div className="bg-card h-20 w-full rounded-none shadow-card" />
        <p className="text-destructive mt-3 text-xs">
          Square corners. Sharp corners are not in the system.
        </p>
      </div>
    </div>
  ),
}
