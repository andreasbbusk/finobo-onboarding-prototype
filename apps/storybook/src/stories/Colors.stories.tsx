import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Foundations / Colors',
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
Finobo Brand 2.0 colour jobs. Cream is the room. Coral is the person in it.

**Hard rules:**
- Cream is never a control. White plus a grey outline means you can act.
- Coral is identity and the one ask. Numbers never wear it. Error never wears it.
- Sage is done, never the CTA. White text on sage. Ink on sage is forbidden.
- Gold is warning, never the CTA. White text on gold. Ink on gold is forbidden.
- Gold carries text on white, not on cream. Directly on cream it may be an icon
  or a border, never a word.
- Destructive is negative trends and danger actions. Never the Go colour.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

const palette = [
  { name: 'Cream', hex: '#F4EBE4', role: 'The room. Never a control.', textDark: true },
  { name: 'Ink', hex: '#354055', role: 'Text, selected fill. 8.85:1 on cream.', textDark: false },
  {
    name: 'Action Coral',
    hex: '#C23543',
    role: 'The one Go action. White 5.41:1. Text on cream 4.64:1.',
    textDark: false,
  },
  {
    name: 'Brand Coral',
    hex: '#E94B5B',
    role: 'Logo and display. Large text only.',
    textDark: false,
  },
  {
    name: 'Ink muted',
    hex: '#5C564F',
    role: 'Quieter ink. 6.16:1 on cream. Not the outline.',
    textDark: false,
  },
  {
    name: 'Sage',
    hex: '#547340',
    role: 'Done / success. White 5.38:1. Text on cream 4.62:1. Never the CTA.',
    textDark: false,
  },
  {
    name: 'Sage wash',
    hex: '#E4EEDC',
    role: 'Tint behind sage. Not a text colour.',
    textDark: true,
  },
  {
    name: 'Coral wash',
    hex: '#FDEEF0',
    role: 'Tint behind coral. Not the Go button.',
    textDark: true,
  },
  {
    name: 'Score rod',
    hex: '#5A242C',
    role: 'The result score bar.',
    textDark: false,
  },
  {
    name: 'Rule',
    hex: '#E8DDD4',
    role: 'Hairline on cream. Not text.',
    textDark: true,
  },
  {
    name: 'Chrome',
    hex: '#E0E0E0',
    role: 'Quiet chrome on white. Not text. Not a hairline on cream.',
    textDark: true,
    border: true,
  },
  {
    name: 'Gold',
    hex: '#A66900',
    role: 'Warning. White 4.52:1. Never the CTA. Mark only on cream.',
    textDark: false,
  },
  { name: 'White', hex: '#FFFFFF', role: 'Surfaces and fields', textDark: true, border: true },
  { name: 'Control', hex: '#66605C', role: 'Outlines and secondary copy', textDark: false },
  {
    name: 'Placeholder',
    hex: '#79736F',
    role: 'Example text in white fields. 4.67:1 on white. Never on cream.',
    textDark: false,
  },
  {
    name: 'Destructive',
    hex: '#B62A1F',
    role: 'Negative trends and destructive actions. Never coral.',
    textDark: false,
  },
]

export const Palette: Story = {
  render: () => (
    <div className="grid gap-4 p-6 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
      {palette.map((c) => (
        <div
          key={c.hex + c.name}
          className="overflow-hidden rounded-2xl shadow-sm"
          style={{ border: c.border ? '1px solid #e5e7eb' : undefined }}
        >
          <div className="h-24 w-full" style={{ backgroundColor: c.hex }} />
          <div className="bg-card p-3">
            <p className="text-sm font-semibold text-foreground">{c.name}</p>
            <p className="font-mono text-xs text-muted-foreground">{c.hex}</p>
            <p className="mt-1 text-xs text-muted-foreground">{c.role}</p>
          </div>
        </div>
      ))}
    </div>
  ),
}

export const SemanticColors: Story = {
  render: () => (
    <div className="flex flex-col gap-4 p-6">
      <div className="rounded-2xl bg-primary p-4">
        <p className="text-sm font-semibold text-primary-foreground">
          primary (Action Coral #C23543)
        </p>
        <p className="text-xs text-primary-foreground">
          The one Go action — text is always white. One coral action per view.
        </p>
      </div>
      <div className="rounded-2xl bg-destructive p-4">
        <p className="text-sm font-semibold text-destructive-foreground">destructive (#B62A1F)</p>
        <p className="text-xs text-destructive-foreground">
          Negative trends and destructive actions. Never the Go colour.
        </p>
      </div>
      <div className="rounded-2xl bg-success p-4">
        <p className="text-sm font-semibold text-success-foreground">success (Sage #547340)</p>
        <p className="text-xs text-success-foreground">Done, never the CTA. White text on sage.</p>
      </div>
      <div className="rounded-2xl bg-warning p-4">
        <p className="text-sm font-semibold text-warning-foreground">warning (Gold #A66900)</p>
        <p className="text-xs text-warning-foreground">
          Caution and pending states. White text on gold. Never the CTA. On cream, an icon or a
          border only.
        </p>
      </div>
      <div className="rounded-2xl bg-secondary p-4">
        <p className="text-sm font-semibold text-secondary-foreground">secondary (Ink #354055)</p>
        <p className="text-xs text-secondary-foreground">Text, selected fill, dense UI.</p>
      </div>
      <div className="rounded-2xl bg-accent p-4">
        <p className="text-sm font-semibold text-accent-foreground">accent (Ink #354055)</p>
        <p className="text-xs text-accent-foreground">
          Highlighted menu row. Same job as selected: ink fill, white text. Cream is never a
          control.
        </p>
      </div>
      <div className="rounded-2xl bg-muted p-4">
        <p className="text-sm font-semibold text-foreground">muted (ink 5% on cream)</p>
        <p className="text-xs text-muted-foreground">
          Quiet fill for skeletons, tab tracks, and muted badges. Not white — white is the card.
        </p>
      </div>
      <div className="bg-background rounded-2xl p-4">
        <p className="text-sm font-semibold text-foreground">background (Cream #F4EBE4)</p>
        <p className="text-xs text-muted-foreground">The room. Never a control.</p>
      </div>
    </div>
  ),
}
