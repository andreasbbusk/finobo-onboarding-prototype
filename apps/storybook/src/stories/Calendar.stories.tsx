import { Calendar } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta<typeof Calendar> = {
  title: 'Form Primitives / Calendar',
  component: Calendar,
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj<typeof Calendar>

export const MonthAndYearSelects: Story = {
  render: function MonthAndYearSelectsStory() {
    const [date, setDate] = useState<Date | undefined>(new Date(2026, 9, 6))
    return <Calendar mode="single" selected={date} onSelect={setDate} />
  },
}

const BOOKING_MONTH = new Date(2026, 9, 1)

/** Weekdays from 7 October, the days the booking API would return slots for. */
function isBookable(date: Date) {
  const weekday = date.getDay()
  return date >= new Date(2026, 9, 7) && weekday !== 0 && weekday !== 6
}

export const BookingSize: Story = {
  render: function BookingSizeStory() {
    const [date, setDate] = useState<Date | undefined>(new Date(2026, 9, 8))
    return (
      <div className="bg-background p-5">
        <div className="bg-card w-88 rounded-2xl p-4">
          <Calendar
            size="lg"
            mode="single"
            captionLayout="label"
            showOutsideDays={false}
            defaultMonth={BOOKING_MONTH}
            selected={date}
            onSelect={setDate}
            modifiers={{ available: isBookable }}
            disabled={(day) => !isBookable(day)}
          />
        </div>
      </div>
    )
  },
}
