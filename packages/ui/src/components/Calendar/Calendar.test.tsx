import { render, screen } from '@testing-library/react'
import { Calendar } from './Calendar'

describe('Calendar', () => {
  it('renders native month and year selects', () => {
    render(<Calendar mode="single" />)

    expect(screen.getByRole('combobox', { name: 'Vælg måned' })).toBeInstanceOf(HTMLSelectElement)
    expect(screen.getByRole('combobox', { name: 'Vælg år' })).toBeInstanceOf(HTMLSelectElement)
  })

  it('paints a selected day with the secondary button colors', () => {
    render(<Calendar mode="single" selected={new Date(2026, 9, 6)} month={new Date(2026, 9, 1)} />)

    const day = screen.getByRole('button', { name: 'tirsdag den 6. oktober 2026, valgt' })
    expect(day.className).toContain('bg-secondary')
    expect(day.className).toContain('text-secondary-foreground')
  })

  it('gives available days a coral wash at the large size', () => {
    render(
      <Calendar
        size="lg"
        mode="single"
        month={new Date(2026, 9, 1)}
        modifiers={{ available: new Date(2026, 9, 7) }}
      />,
    )

    const day = screen.getByRole('button', { name: 'onsdag den 7. oktober 2026' })
    expect(day.className).toContain('bg-coral-wash')
    expect(day.className).toContain('rounded-full')
  })

  it('keeps a selected day round at the start of a week at the large size', () => {
    render(
      <Calendar
        size="lg"
        mode="single"
        selected={new Date(2026, 9, 5)}
        month={new Date(2026, 9, 1)}
      />,
    )

    const cell = screen.getByRole('button', {
      name: 'mandag den 5. oktober 2026, valgt',
    }).parentElement
    expect(cell?.className).not.toContain('rounded-s-lg')
  })
})
