import {
  Button,
  IconButton,
  Tooltip,
  TooltipContent,
  TooltipProvider,
  TooltipTrigger,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const CopyIcon = () => (
  <svg
    className="h-4 w-4"
    viewBox="0 0 16 16"
    fill="none"
    stroke="currentColor"
    strokeWidth="1.5"
    aria-hidden="true"
  >
    <rect x="5" y="5" width="9" height="9" rx="1.5" />
    <path d="M2 11V3a1 1 0 011-1h8" strokeLinecap="round" />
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

const meta: Meta = {
  title: 'Overlays / Tooltip',
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Accessible hover/focus hint built on Base UI Tooltip.

- Use Tooltip for **read-only hints** — labels for icon buttons, abbreviation explanations, additional context.
- Do not put interactive content (buttons, links, forms) inside a tooltip — use Popover instead.
- Always wrap usage in \`TooltipProvider\` (once at the app root, or per story).
- Tooltip content is **not** accessible on touch screens — never put critical information in a tooltip.
- The \`aria-label\` on the trigger is the primary accessible label; \`TooltipContent\` is supplementary.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <TooltipProvider>
      <Tooltip>
        <TooltipTrigger render={<Button variant="outline" />}>Hover me</TooltipTrigger>
        <TooltipContent>This is additional context about the action.</TooltipContent>
      </Tooltip>
    </TooltipProvider>
  ),
}

export const OnIconButton: Story = {
  render: () => (
    <TooltipProvider>
      <div className="flex items-center gap-2">
        <Tooltip>
          <TooltipTrigger render={<IconButton aria-label="Edit record" />}>
            <EditIcon />
          </TooltipTrigger>
          <TooltipContent>Edit record</TooltipContent>
        </Tooltip>
        <Tooltip>
          <TooltipTrigger render={<IconButton aria-label="Copy link" />}>
            <CopyIcon />
          </TooltipTrigger>
          <TooltipContent>Copy link</TooltipContent>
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
          'The primary use case: surface the aria-label of an IconButton visually on hover/focus.',
      },
    },
  },
}

export const AllSides: Story = {
  render: () => (
    <TooltipProvider>
      <div className="grid grid-cols-3 gap-4 p-12 place-items-center">
        <div />
        <Tooltip>
          <TooltipTrigger render={<Button variant="outline" size="sm" />}>Top</TooltipTrigger>
          <TooltipContent side="top">Appears above</TooltipContent>
        </Tooltip>
        <div />
        <Tooltip>
          <TooltipTrigger render={<Button variant="outline" size="sm" />}>Left</TooltipTrigger>
          <TooltipContent side="left">Appears to the left</TooltipContent>
        </Tooltip>
        <div />
        <Tooltip>
          <TooltipTrigger render={<Button variant="outline" size="sm" />}>Right</TooltipTrigger>
          <TooltipContent side="right">Appears to the right</TooltipContent>
        </Tooltip>
        <div />
        <Tooltip>
          <TooltipTrigger render={<Button variant="outline" size="sm" />}>Bottom</TooltipTrigger>
          <TooltipContent side="bottom">Appears below</TooltipContent>
        </Tooltip>
        <div />
      </div>
    </TooltipProvider>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Control placement with the side prop. The tooltip auto-flips if there is not enough space.',
      },
    },
  },
}
