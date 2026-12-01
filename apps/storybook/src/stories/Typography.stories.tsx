import { Alert, AlertTitle, Card, CardDescription, CardHeader, CardTitle } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Foundations / Typography',
  parameters: {
    docs: {
      description: {
        component: `
Named type roles. Look is global — use \`text-h3\`, not \`text-2xl\`. HTML \`h1\`–\`h6\`
is document outline; the role class is the look. H6 and body share 16px; weight
is the only difference. Values: \`packages/tokens/src/tokens.css\`. Token rules:
\`packages/tokens/AGENTS.md\`.

| Role | Class | Size | Weight |
|---|---|---|---|
| Display | \`text-display\` | 72px | 700 |
| H1 | \`text-h1\` | 48px | 700 |
| H2 | \`text-h2\` | 30px | 600 |
| H3 | \`text-h3\` | 24px | 600 |
| H4 | \`text-h4\` | 20px | 600 |
| H5 | \`text-h5\` | 18px | 600 |
| H6 | \`text-h6\` | 16px | 600 |
| Body | \`text-body\` | 16px | 400 |
| Small | \`text-small\` | 14px | 400 |
| Caption | \`text-caption\` | 12px | 400 |

One typeface (Montserrat). Display and H1–H6 use \`text-balance\`. Body, small, and
caption use \`text-pretty\`. Numbers use \`tabular-nums\`. No all-caps.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

const ROLES = [
  {
    role: 'Display',
    token: 'text-display',
    className: 'font-display text-display font-bold text-balance text-foreground',
    size: '72px',
    weight: '700',
    sample: 'Omlægning',
  },
  {
    role: 'H1',
    token: 'text-h1',
    className: 'font-heading text-h1 font-bold text-balance text-foreground',
    size: '48px',
    weight: '700',
    sample: 'Save more with Finobo',
  },
  {
    role: 'H2',
    token: 'text-h2',
    className: 'font-heading text-h2 font-semibold text-balance text-foreground',
    size: '30px',
    weight: '600',
    sample: 'Your loan at a better rate',
  },
  {
    role: 'H3',
    token: 'text-h3',
    className: 'font-heading text-h3 font-semibold text-balance text-foreground',
    size: '24px',
    weight: '600',
    sample: 'Monthly overview',
  },
  {
    role: 'H4',
    token: 'text-h4',
    className: 'font-heading text-h4 font-semibold text-balance text-foreground',
    size: '20px',
    weight: '600',
    sample: 'Fixed rate period',
  },
  {
    role: 'H5',
    token: 'text-h5',
    className: 'font-heading text-h5 font-semibold text-balance text-foreground',
    size: '18px',
    weight: '600',
    sample: 'Next payment',
  },
  {
    role: 'H6',
    token: 'text-h6',
    className: 'font-heading text-h6 font-semibold text-balance text-foreground',
    size: '16px',
    weight: '600',
    sample: 'Loan details',
  },
  {
    role: 'Body',
    token: 'text-body',
    className: 'text-body font-normal text-pretty text-foreground',
    size: '16px',
    weight: '400',
    sample:
      'Finobo helps you find better interest rates and save more every month. We compare your current loans with the best alternatives on the market.',
  },
  {
    role: 'Small',
    token: 'text-small',
    className: 'text-small font-normal text-pretty text-foreground',
    size: '14px',
    weight: '400',
    sample: 'Disclaimer: Interest rates may vary. Subject to credit check and approval.',
  },
  {
    role: 'Caption',
    token: 'text-caption',
    className: 'text-caption font-normal text-pretty text-muted-foreground',
    size: '12px',
    weight: '400',
    sample: 'Last updated 2 hours ago',
  },
] as const

export const TypeScale: Story = {
  render: () => (
    <div className="flex flex-col gap-8 p-6">
      {ROLES.map((row) => (
        <div key={row.role}>
          <p className="mb-1 text-caption text-muted-foreground">
            {row.role} — {row.token} · {row.size} · {row.weight}
          </p>
          <p className={row.className}>{row.sample}</p>
        </div>
      ))}
      <hr className="border-border" />
      <div>
        <p className="mb-1 text-caption text-muted-foreground">
          Numeric — Montserrat, tabular figures, never monospace
        </p>
        <p className="font-numeric text-h2 font-semibold tabular-nums text-foreground">
          47.200 kr.
        </p>
      </div>
    </div>
  ),
}

export const ComponentTitles: Story = {
  parameters: {
    a11y: {
      config: {
        rules: [
          { id: 'region', enabled: false },
          { id: 'heading-order', enabled: false },
        ],
      },
    },
  },
  render: () => (
    <div className="flex flex-col gap-6 p-6">
      <p className="text-small text-pretty text-muted-foreground">
        CardTitle and AlertTitle already pick H4 and H5. Do not restyle them at the call site.
      </p>
      <Card className="max-w-sm">
        <CardHeader>
          <CardTitle>Monthly savings</CardTitle>
          <CardDescription>Your savings compared to a traditional bank.</CardDescription>
        </CardHeader>
      </Card>
      <Alert className="max-w-sm">
        <AlertTitle>Check your inbox</AlertTitle>
      </Alert>
    </div>
  ),
}

export const DoAndDont: Story = {
  render: () => (
    <div className="bg-card flex flex-col gap-6 rounded-2xl p-6">
      <div className="border-success bg-success/10 rounded-2xl border p-4">
        <p className="text-success mb-3 text-small font-semibold">Do</p>
        <h2 className="font-heading text-h3 font-semibold text-balance text-foreground">
          Save more with Finobo
        </h2>
        <p className="mt-1 text-caption text-muted-foreground">Title Case heading — correct</p>
      </div>
      <div className="border-destructive bg-destructive/10 rounded-2xl border p-4">
        <p className="text-destructive mb-3 text-small font-semibold">Don&apos;t</p>
        <h2 className="font-heading text-h3 font-semibold uppercase text-foreground">
          SAVE MORE WITH FINOBO
        </h2>
        <p className="mt-1 text-caption text-destructive">
          All-caps is forbidden — use Title Case or sentence case
        </p>
      </div>
    </div>
  ),
}
