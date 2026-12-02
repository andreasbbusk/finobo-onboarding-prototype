import { Input } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Input> = {
  title: 'Form Primitives / Input',
  component: Input,
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj<typeof Input>

export const Default: Story = {
  args: { placeholder: 'Enter text…', type: 'text', 'aria-label': 'Example' },
}

export const WithError: Story = {
  args: {
    placeholder: 'Enter text…',
    hasError: true,
    value: 'bad value',
    readOnly: true,
    'aria-label': 'Example',
  },
}

export const Disabled: Story = {
  args: { placeholder: 'Not editable', disabled: true, 'aria-label': 'Example' },
}

export const Password: Story = {
  args: { type: 'password', placeholder: '••••••••', 'aria-label': 'Password' },
}

export const WithAdornments: Story = {
  render: () => (
    <div className="flex max-w-sm flex-col gap-3">
      <Input
        placeholder="Search…"
        aria-label="Search"
        startAdornment={
          <svg
            className="h-4 w-4"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            aria-hidden="true"
          >
            <circle cx="11" cy="11" r="8" />
            <path d="M21 21l-4.35-4.35" strokeLinecap="round" />
          </svg>
        }
      />
      <Input
        type="number"
        placeholder="0.00"
        aria-label="Amount"
        endAdornment={<span className="text-xs font-medium">DKK</span>}
      />
    </div>
  ),
}
