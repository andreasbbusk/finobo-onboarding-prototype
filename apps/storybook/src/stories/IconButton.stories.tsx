import { IconButton, Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const PlusIcon = () => (
  <svg className="h-4 w-4" viewBox="0 0 16 16" fill="none" aria-hidden="true">
    <path d="M8 3v10M3 8h10" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" />
  </svg>
)

const EditIcon = () => (
  <svg className="h-4 w-4" viewBox="0 0 16 16" fill="none" aria-hidden="true">
    <path
      d="M11 2l3 3-9 9H2v-3l9-9z"
      stroke="currentColor"
      strokeWidth="1.5"
      strokeLinecap="round"
      strokeLinejoin="round"
    />
  </svg>
)

const TrashIcon = () => (
  <svg className="h-4 w-4" viewBox="0 0 16 16" fill="none" aria-hidden="true">
    <path
      d="M2 4h12M5 4V2h6v2M6 7v5M10 7v5M3 4l1 9h8l1-9"
      stroke="currentColor"
      strokeWidth="1.5"
      strokeLinecap="round"
      strokeLinejoin="round"
    />
  </svg>
)

const meta: Meta<typeof IconButton> = {
  title: 'Form Primitives / IconButton',
  component: IconButton,
  tags: ['autodocs'],
  argTypes: {
    variant: {
      control: 'select',
      options: ['primary', 'destructive', 'secondary', 'outline'],
    },
    size: {
      control: 'select',
      options: ['sm', 'md', 'lg'],
    },
  },
  parameters: {
    docs: {
      description: {
        component: `
Icon-only button. Same filled variants as \`Button\` (\`primary\`, \`destructive\`, \`secondary\`, \`outline\`), restricted to a square touch target. With no variant, it stays transparent.

**Accessibility rule:** \`aria-label\` is required — there is no visible text to describe the action. Always write a clear, action-oriented label (e.g. "Close dialog", not "X").

**Minimum touch target:** 44 × 44 px (enforced by the \`md\` size default). Do not go below \`sm\` for primary actions.

**Pairing with Tooltip:** Wrap in a \`Tooltip\` to surface the \`aria-label\` visually on hover/focus.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof IconButton>

export const Default: Story = {
  args: {
    'aria-label': 'Add item',
    children: <PlusIcon />,
  },
}

export const AllVariants: Story = {
  render: () => (
    <div className="flex flex-wrap items-center gap-3 p-4">
      <IconButton aria-label="Add (primary)" variant="primary">
        <PlusIcon />
      </IconButton>
      <IconButton aria-label="Delete (destructive)" variant="destructive">
        <TrashIcon />
      </IconButton>
      <IconButton aria-label="Edit (secondary)" variant="secondary">
        <EditIcon />
      </IconButton>
      <IconButton aria-label="Add (outline)" variant="outline">
        <PlusIcon />
      </IconButton>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'All four variants. Use destructive only for irreversible delete actions.',
      },
    },
  },
}

export const Sizes: Story = {
  render: () => (
    <div className="flex items-center gap-4 p-4">
      <IconButton aria-label="Add (small)" variant="outline" size="sm">
        <PlusIcon />
      </IconButton>
      <IconButton aria-label="Add (medium)" variant="outline" size="md">
        <PlusIcon />
      </IconButton>
      <IconButton aria-label="Add (large)" variant="outline" size="lg">
        <PlusIcon />
      </IconButton>
    </div>
  ),
}

export const Disabled: Story = {
  args: {
    'aria-label': 'Add item',
    children: <PlusIcon />,
    variant: 'primary',
    disabled: true,
  },
}

export const WithTooltip: Story = {
  render: () => (
    <TooltipProvider>
      <div className="flex gap-3 p-4">
        <Tooltip>
          <TooltipTrigger render={<IconButton aria-label="Edit record" />}>
            <EditIcon />
          </TooltipTrigger>
          <TooltipContent>Edit record</TooltipContent>
        </Tooltip>
        <Tooltip>
          <TooltipTrigger render={<IconButton aria-label="Delete record" />}>
            <TrashIcon />
          </TooltipTrigger>
          <TooltipContent>Delete record</TooltipContent>
        </Tooltip>
      </div>
    </TooltipProvider>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Wrap in a Tooltip to surface the label visually. The aria-label and tooltip text should match.',
      },
    },
  },
}
