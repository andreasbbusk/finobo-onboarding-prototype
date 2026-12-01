import { DatePicker } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta<typeof DatePicker> = {
  title: 'Form Primitives / Date Picker',
  component: DatePicker,
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj<typeof DatePicker>

export const Empty: Story = {
  render: function EmptyStory() {
    const [date, setDate] = useState<Date | null>()
    return <DatePicker aria-label="Dato" value={date} onChange={setDate} />
  },
}

export const WithDate: Story = {
  render: function WithDateStory() {
    const [date, setDate] = useState<Date | null | undefined>(new Date(2026, 9, 6))
    return <DatePicker aria-label="Dato" value={date} onChange={setDate} />
  },
}

export const WithError: Story = {
  args: {
    'aria-label': 'Dato',
    hasError: true,
    value: new Date(2026, 9, 6),
  },
}
