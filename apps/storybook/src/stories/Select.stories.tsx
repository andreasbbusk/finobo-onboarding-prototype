import {
  FormField,
  HelperText,
  Label,
  Select,
  SelectContent,
  SelectGroup,
  SelectItem,
  SelectLabel,
  SelectSeparator,
  SelectTrigger,
  SelectValue,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof SelectTrigger> = {
  title: 'Form Primitives / Select',
  component: SelectTrigger,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Accessible dropdown select built on Base UI Select.

- Keyboard navigable: Arrow keys browse options, Enter/Space selects, Escape closes.
- Pass \`hasError\` on \`SelectTrigger\` to show the red error ring — consistent with Input error state.
- Wrap \`SelectTrigger\` in a \`FormField\` for accessible label association.
- Use \`SelectGroup\` + \`SelectLabel\` to organise long option lists into named sections.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof SelectTrigger>

export const Default: Story = {
  render: () => (
    <Select>
      <SelectTrigger className="w-56" aria-label="Repayment period">
        <SelectValue placeholder="Select a period" />
      </SelectTrigger>
      <SelectContent>
        <SelectItem value="6">6 months</SelectItem>
        <SelectItem value="12">12 months</SelectItem>
        <SelectItem value="24">24 months</SelectItem>
        <SelectItem value="36">36 months</SelectItem>
      </SelectContent>
    </Select>
  ),
}

export const WithError: Story = {
  render: () => (
    <Select>
      <SelectTrigger className="w-56" hasError aria-label="Repayment period">
        <SelectValue placeholder="Select a period" />
      </SelectTrigger>
      <SelectContent>
        <SelectItem value="6">6 months</SelectItem>
        <SelectItem value="12">12 months</SelectItem>
      </SelectContent>
    </Select>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Pass hasError to show the destructive focus ring. Pair with an error message below via FormField.',
      },
    },
  },
}

const HALF_HOURS = Array.from(
  { length: 48 },
  (_, index) => `${String(Math.floor(index / 2)).padStart(2, '0')}:${index % 2 ? '30' : '00'}`,
)

export const LongList: Story = {
  render: () => (
    <Select defaultValue="09:00">
      <SelectTrigger className="w-32 tabular-nums" aria-label="Opens at">
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        {HALF_HOURS.map((time) => (
          <SelectItem key={time} value={time} className="tabular-nums">
            {time}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'A list taller than the popup scrolls under arrows that stay opaque, and the chosen item scrolls into view clear of them. It opens above everything on the page, a phone layout included.',
      },
    },
  },
}

export const Disabled: Story = {
  render: () => (
    <Select disabled>
      <SelectTrigger className="w-56" aria-label="Repayment period">
        <SelectValue placeholder="Not available" />
      </SelectTrigger>
      <SelectContent>
        <SelectItem value="12">12 months</SelectItem>
      </SelectContent>
    </Select>
  ),
}

export const WithGroups: Story = {
  render: () => (
    <Select>
      <SelectTrigger className="w-64" aria-label="Bank">
        <SelectValue placeholder="Choose a bank" />
      </SelectTrigger>
      <SelectContent>
        <SelectGroup>
          <SelectLabel>Major banks</SelectLabel>
          <SelectItem value="danske">Danske Bank</SelectItem>
          <SelectItem value="nordea">Nordea</SelectItem>
          <SelectItem value="jyske">Jyske Bank</SelectItem>
        </SelectGroup>
        <SelectSeparator />
        <SelectGroup>
          <SelectLabel>Digital banks</SelectLabel>
          <SelectItem value="lunar">Lunar</SelectItem>
          <SelectItem value="anyday">Anyday</SelectItem>
        </SelectGroup>
      </SelectContent>
    </Select>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Group related options with SelectGroup + SelectLabel for long or categorised lists.',
      },
    },
  },
}

export const InFormField: Story = {
  render: () => (
    <FormField>
      <Label>Repayment period</Label>
      <Select>
        <SelectTrigger className="w-full">
          <SelectValue placeholder="Select a period" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="6">6 months</SelectItem>
          <SelectItem value="12">12 months</SelectItem>
          <SelectItem value="24">24 months</SelectItem>
          <SelectItem value="36">36 months</SelectItem>
        </SelectContent>
      </Select>
      <HelperText>Choose how long you want to repay the loan.</HelperText>
    </FormField>
  ),
  parameters: {
    docs: {
      description: { story: 'Wrap in FormField to attach a label and helper text accessibly.' },
    },
  },
}
