import {
  Button,
  FormField,
  Input,
  Label,
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const InfoIcon = () => (
  <svg
    className="h-4 w-4"
    viewBox="0 0 16 16"
    fill="none"
    stroke="currentColor"
    strokeWidth="1.5"
    aria-hidden="true"
  >
    <circle cx="8" cy="8" r="6.5" />
    <path d="M8 7.5v4M8 5.5v.5" strokeLinecap="round" />
  </svg>
)

const meta: Meta = {
  title: 'Overlays / Popover',
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Floating content panel anchored to a trigger, built on Base UI Popover.

- Use Popover for interactive content (forms, filters, pickers). Use Tooltip for read-only hints.
- Keyboard: Tab navigates inside the popover, Escape closes.
- The popover auto-positions to avoid viewport overflow.
- \`align\` (start | center | end) and \`side\` (top | right | bottom | left) control placement.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <Popover>
      <PopoverTrigger render={<Button variant="outline" />}>More info</PopoverTrigger>
      <PopoverContent className="w-72">
        <p className="text-sm text-foreground font-medium">Annual Percentage Rate (APR)</p>
        <p className="mt-1 text-xs text-muted-foreground">
          The APR is the total cost of borrowing expressed as a yearly rate. It includes both the
          interest rate and any fees.
        </p>
      </PopoverContent>
    </Popover>
  ),
}

export const WithForm: Story = {
  render: () => (
    <Popover>
      <PopoverTrigger render={<Button variant="outline" />}>Set reminder</PopoverTrigger>
      <PopoverContent className="w-72">
        <div className="flex flex-col gap-3">
          <p className="text-sm font-medium text-foreground">Set a reminder</p>
          <FormField>
            <Label>Date</Label>
            <Input type="date" />
          </FormField>
          <FormField>
            <Label>Note</Label>
            <Input placeholder="Optional note…" />
          </FormField>
          <Button variant="primary" className="w-full">
            Save reminder
          </Button>
        </div>
      </PopoverContent>
    </Popover>
  ),
  parameters: {
    docs: {
      description: { story: 'Popover suits lightweight forms. For larger forms use a Drawer.' },
    },
  },
}

export const InlineInfoIcon: Story = {
  render: () => (
    <div className="flex items-center gap-1.5 text-sm text-foreground">
      <span>Annual interest rate</span>
      <Popover>
        <PopoverTrigger
          render={
            <button
              type="button"
              className="inline-flex items-center rounded-pill text-muted-foreground hover:text-foreground focus:ring-ring focus:outline-none focus:ring-2"
              aria-label="What is the annual interest rate?"
            />
          }
        >
          <InfoIcon />
        </PopoverTrigger>
        <PopoverContent className="w-64">
          <p className="text-xs text-muted-foreground">
            The annual interest rate is the cost you pay each year to borrow money, expressed as a
            percentage.
          </p>
        </PopoverContent>
      </Popover>
    </div>
  ),
  parameters: {
    docs: {
      description: {
        story: 'An info-icon trigger is a common pattern for contextual help next to form labels.',
      },
    },
  },
}
