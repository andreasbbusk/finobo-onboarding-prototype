import { Button, EmptyState } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const InboxIcon = () => (
  <svg
    className="h-6 w-6"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    strokeWidth="1.5"
    aria-hidden="true"
  >
    <path
      d="M3 8l9-5 9 5v10a2 2 0 01-2 2H5a2 2 0 01-2-2V8z"
      strokeLinecap="round"
      strokeLinejoin="round"
    />
    <path d="M9 21V12h6v9" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
)

const SearchIcon = () => (
  <svg
    className="h-6 w-6"
    viewBox="0 0 24 24"
    fill="none"
    stroke="currentColor"
    strokeWidth="1.5"
    aria-hidden="true"
  >
    <circle cx="11" cy="11" r="8" />
    <path d="M21 21l-4.35-4.35" strokeLinecap="round" strokeLinejoin="round" />
  </svg>
)

const meta: Meta<typeof EmptyState> = {
  title: 'Feedback / EmptyState',
  component: EmptyState,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Centred empty-state panel for lists, tables, and content areas that have no data yet.

- Always include a \`title\` that explains what is missing.
- Provide a \`description\` to tell the user why it's empty or what they can do.
- Add an \`action\` (usually a \`Button\`) when the user can directly resolve the empty state.
- The dashed border visually signals "this area is intentionally empty — add something here."
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof EmptyState>

export const Default: Story = {
  args: {
    title: 'No offers yet',
    description:
      'Your personalised loan offers will appear here once we have processed your application.',
  },
}

export const WithAction: Story = {
  args: {
    title: 'No loans found',
    description: 'You have not applied for any loans. Start by filling in your details.',
    action: <Button variant="primary">Apply now</Button>,
  },
}

export const WithIcon: Story = {
  args: {
    icon: <InboxIcon />,
    title: 'Your inbox is empty',
    description: 'When you receive messages from Finobo, they will appear here.',
  },
}

export const NoResults: Story = {
  render: () => (
    <EmptyState
      icon={<SearchIcon />}
      title="No results"
      description="Try adjusting your search or filters to find what you're looking for."
      action={
        <Button variant="outline" onClick={() => {}}>
          Clear filters
        </Button>
      }
    />
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Use for search or filter results that return nothing. Provide a way to reset the filters.',
      },
    },
  },
}

export const Minimal: Story = {
  args: {
    title: 'Nothing here yet',
  },
}
