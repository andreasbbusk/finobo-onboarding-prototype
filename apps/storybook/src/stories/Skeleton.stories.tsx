import { Skeleton } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Skeleton> = {
  title: 'Feedback / Skeleton',
  component: Skeleton,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Animated loading placeholder. Mimics the shape of the content that is loading so the layout does not shift when data arrives.

- Match the skeleton dimensions as closely as possible to the real content.
- Use multiple \`Skeleton\` elements composed together to replicate complex layouts (cards, tables, list items).
- Do not use a skeleton for operations shorter than ~300 ms — prefer a \`Spinner\` for actions.
- The pulse animation runs via \`animate-pulse\` (Tailwind) and automatically respects \`prefers-reduced-motion\`.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Skeleton>

export const Text: Story = {
  render: () => (
    <div className="flex flex-col gap-2 w-64">
      <Skeleton className="h-4 w-full" />
      <Skeleton className="h-4 w-4/5" />
      <Skeleton className="h-4 w-3/5" />
    </div>
  ),
  parameters: {
    docs: {
      description: { story: 'Simulate a block of body text: vary the widths so it looks natural.' },
    },
  },
}

export const Avatar: Story = {
  render: () => (
    <div className="flex items-center gap-3">
      <Skeleton className="h-10 w-10 rounded-pill" />
      <div className="flex flex-col gap-1.5">
        <Skeleton className="h-4 w-32" />
        <Skeleton className="h-3 w-24" />
      </div>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'Combine a circular and rectangular skeleton to represent a user row.',
      },
    },
  },
}

export const Card: Story = {
  render: () => (
    <div className="flex w-72 flex-col gap-4">
      <div className="flex items-center gap-3">
        <Skeleton className="h-10 w-10 rounded-pill" />
        <div className="flex flex-col gap-1.5 flex-1">
          <Skeleton className="h-4 w-3/4" />
          <Skeleton className="h-3 w-1/2" />
        </div>
      </div>
      <Skeleton className="h-28 w-full rounded-2xl" />
      <div className="flex flex-col gap-2">
        <Skeleton className="h-3 w-full" />
        <Skeleton className="h-3 w-4/5" />
      </div>
    </div>
  ),
  parameters: {
    docs: {
      description: { story: 'A card-shaped skeleton replicates the layout before content loads.' },
    },
  },
}

export const TableRows: Story = {
  render: () => (
    <div className="flex flex-col gap-3 w-full max-w-lg">
      {(['row-1', 'row-2', 'row-3', 'row-4'] as const).map((id) => (
        <div key={id} className="flex gap-4">
          <Skeleton className="h-4 w-1/4" />
          <Skeleton className="h-4 w-2/5" />
          <Skeleton className="h-4 w-1/5 ml-auto" />
        </div>
      ))}
    </div>
  ),
  parameters: {
    docs: {
      description: { story: 'Simulate table rows while data is fetching.' },
    },
  },
}
