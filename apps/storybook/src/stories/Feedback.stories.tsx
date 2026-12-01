import { Button, EmptyState, Skeleton, Spinner } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Feedback / Loading & Empty States',
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj

export const SkeletonCard: Story = {
  render: () => (
    <div className="flex max-w-sm flex-col gap-3">
      <Skeleton className="h-6 w-3/4" />
      <Skeleton className="h-4 w-full" />
      <Skeleton className="h-4 w-5/6" />
      <Skeleton className="h-4 w-2/3" />
      <div className="mt-2 flex gap-2">
        <Skeleton className="h-10 w-28 rounded-pill" />
        <Skeleton className="h-10 w-20 rounded-pill" />
      </div>
    </div>
  ),
}

export const Spinners: Story = {
  render: () => (
    <div className="flex items-center gap-6 p-4">
      <Spinner size="sm" />
      <Spinner size="md" />
      <Spinner size="lg" />
    </div>
  ),
}

export const EmptyStateDefault: Story = {
  render: () => (
    <EmptyState
      icon={
        <svg
          className="h-6 w-6"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.5"
          aria-hidden="true"
        >
          <path
            d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
        </svg>
      }
      title="No applications yet"
      description="Once you submit an application it will appear here."
      action={
        <Button variant="primary" size="sm">
          Start application
        </Button>
      }
    />
  ),
}
