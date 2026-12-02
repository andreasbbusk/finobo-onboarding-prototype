import { Button, Spinner } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Spinner> = {
  title: 'Feedback / Spinner',
  component: Spinner,
  tags: ['autodocs'],
  argTypes: {
    size: {
      control: 'select',
      options: ['sm', 'md', 'lg'],
    },
  },
  parameters: {
    docs: {
      description: {
        component: `
Accessible loading indicator with an ARIA live region.

- The \`label\` prop is announced by screen readers (defaults to "Loading…"). Customise it when context matters (e.g. "Saving changes…").
- Use \`sm\` inside inline elements (buttons, badges). Use \`md\` for content area loading. Use \`lg\` for full-page loading states.
- Prefer \`Skeleton\` over Spinner when the content layout is predictable — skeletons prevent layout shift.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Spinner>

export const Default: Story = {
  args: { size: 'md' },
}

export const Sizes: Story = {
  render: () => (
    <div className="flex items-center gap-6 p-4">
      <div className="flex flex-col items-center gap-2">
        <Spinner size="sm" />
        <span className="text-xs text-muted-foreground">sm</span>
      </div>
      <div className="flex flex-col items-center gap-2">
        <Spinner size="md" />
        <span className="text-xs text-muted-foreground">md</span>
      </div>
      <div className="flex flex-col items-center gap-2">
        <Spinner size="lg" />
        <span className="text-xs text-muted-foreground">lg</span>
      </div>
    </div>
  ),
}

export const WithCustomLabel: Story = {
  args: { size: 'md', label: 'Saving changes…' },
  parameters: {
    docs: {
      description: {
        story: 'Set a descriptive label when the context is important for screen reader users.',
      },
    },
  },
}

export const InButton: Story = {
  render: () => (
    <Button variant="primary" disabled className="flex items-center gap-2">
      <Spinner size="sm" label="Submitting…" />
      Submitting…
    </Button>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Embed an sm Spinner inside a disabled Button to show an in-progress action.',
      },
    },
  },
}

export const CenteredLoading: Story = {
  render: () => (
    <div className="flex h-40 items-center justify-center">
      <Spinner size="lg" label="Loading offers…" />
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Use a large Spinner centered in a card or content area while data loads.',
      },
    },
  },
}
