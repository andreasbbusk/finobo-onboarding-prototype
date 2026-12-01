import { Container } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Container> = {
  title: 'Layout & Surfaces / Container',
  component: Container,
  tags: ['autodocs'],
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
Responsive page-width wrapper. Centres content horizontally and applies consistent horizontal padding across breakpoints.

- Wrap each page's top-level content in a single \`Container\`.
- Do not nest \`Container\` components — use only one per page.
- Full-bleed sections (hero images, coloured bands) should live outside the Container, with their inner content wrapped in one.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Container>

export const Default: Story = {
  render: () => (
    <Container>
      <div className="rounded-2xl border border-dashed border-border bg-card p-6 text-center text-sm text-muted-foreground">
        Page content goes here — the Container constrains max-width and adds responsive padding.
      </div>
    </Container>
  ),
}

export const WithPageContent: Story = {
  render: () => (
    <div className="bg-background py-8">
      <Container>
        <div className="flex flex-col gap-6">
          <div>
            <h1 className="font-heading text-2xl font-bold text-foreground">Your loan offers</h1>
            <p className="mt-1 text-sm text-muted-foreground">
              We found 3 personalised offers for you.
            </p>
          </div>
          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {[1, 2, 3].map((i) => (
              <div key={i} className="rounded-2xl border border-border bg-card p-5">
                <p className="text-sm font-semibold text-foreground">Offer {i}</p>
                <p className="mt-1 text-xs text-muted-foreground">50,000 kr. — 36 months</p>
              </div>
            ))}
          </div>
        </div>
      </Container>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'A typical page layout: Container wrapping a heading and a responsive card grid.',
      },
    },
  },
}
