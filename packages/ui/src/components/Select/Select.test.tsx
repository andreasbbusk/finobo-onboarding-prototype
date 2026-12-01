import { render, screen } from '@testing-library/react'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from './Select'

function SelectFixture({ onValueChange }: { onValueChange?: (value: string | null) => void }) {
  return (
    <Select onValueChange={onValueChange}>
      <SelectTrigger aria-label="Pick fruit">
        <SelectValue placeholder="Select a fruit" />
      </SelectTrigger>
      <SelectContent>
        <SelectItem value="apple">Apple</SelectItem>
        <SelectItem value="banana">Banana</SelectItem>
        <SelectItem value="cherry">Cherry</SelectItem>
      </SelectContent>
    </Select>
  )
}

describe('Select', () => {
  it('renders a trigger button', () => {
    render(<SelectFixture />)
    expect(screen.getByRole('combobox')).toBeInTheDocument()
  })

  it('uses the placeholder as the accessible name when unlabeled', () => {
    render(
      <Select>
        <SelectTrigger>
          <SelectValue placeholder="Select a fruit" />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="apple">Apple</SelectItem>
        </SelectContent>
      </Select>,
    )
    expect(screen.getByRole('combobox', { name: 'Select a fruit' })).toBeInTheDocument()
  })

  it('shows placeholder text before selection', () => {
    render(<SelectFixture />)
    expect(screen.getByText('Select a fruit')).toBeInTheDocument()
  })

  it('trigger is closed by default', () => {
    render(<SelectFixture />)
    expect(screen.getByRole('combobox')).toHaveAttribute('aria-expanded', 'false')
  })

  it('trigger has correct ARIA attributes when closed', () => {
    render(<SelectFixture />)
    const trigger = screen.getByRole('combobox')
    expect(trigger).toHaveAttribute('aria-expanded', 'false')
    expect(trigger).toHaveAttribute('aria-autocomplete', 'none')
  })

  it('shows controlled value when provided', () => {
    render(
      <Select value="apple">
        <SelectTrigger aria-label="Fruit">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="apple">Apple</SelectItem>
        </SelectContent>
      </Select>,
    )
    expect(screen.getByText('Apple')).toBeInTheDocument()
  })

  it('uses controlled value for aria-label display', () => {
    render(
      <Select value="banana">
        <SelectTrigger aria-label="Fruit">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="apple">Apple</SelectItem>
          <SelectItem value="banana">Banana</SelectItem>
        </SelectContent>
      </Select>,
    )
    expect(screen.getByText('Banana')).toBeInTheDocument()
  })

  it('applies hasError styles to trigger', () => {
    render(
      <Select>
        <SelectTrigger hasError data-testid="trigger">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="a">A</SelectItem>
        </SelectContent>
      </Select>,
    )
    expect(screen.getByTestId('trigger').className).toContain('border-destructive')
  })

  it('sets aria-invalid on trigger when hasError is true', () => {
    render(
      <Select>
        <SelectTrigger hasError>
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="a">A</SelectItem>
        </SelectContent>
      </Select>,
    )
    expect(screen.getByRole('combobox')).toHaveAttribute('aria-invalid', 'true')
  })

  it('squares inner corners on first and last options', () => {
    render(
      <Select open>
        <SelectTrigger aria-label="Fruit">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value="apple">Apple</SelectItem>
          <SelectItem value="banana">Banana</SelectItem>
        </SelectContent>
      </Select>,
    )
    expect(screen.getByRole('option', { name: 'Apple' }).className).toContain('rounded-sm')
    expect(screen.getByRole('option', { name: 'Apple' }).className).toContain('first:rounded-t-xl')
    expect(screen.getByRole('option', { name: 'Banana' }).className).toContain('last:rounded-b-xl')
  })
})
