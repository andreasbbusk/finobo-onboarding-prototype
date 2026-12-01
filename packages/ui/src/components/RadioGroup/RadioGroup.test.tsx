import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RadioGroup, RadioGroupItem } from './RadioGroup'

describe('RadioGroup', () => {
  it('renders radio buttons', () => {
    render(
      <RadioGroup>
        <RadioGroupItem value="a" aria-label="Option A" />
        <RadioGroupItem value="b" aria-label="Option B" />
      </RadioGroup>,
    )
    expect(screen.getAllByRole('radio')).toHaveLength(2)
  })

  it('selects the defaultValue item', () => {
    render(
      <RadioGroup defaultValue="b">
        <RadioGroupItem value="a" aria-label="A" />
        <RadioGroupItem value="b" aria-label="B" />
      </RadioGroup>,
    )
    expect(screen.getByRole('radio', { name: 'B' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'A' })).not.toBeChecked()
  })

  it('fires onValueChange when an item is selected', async () => {
    const user = userEvent.setup()
    const onValueChange = vi.fn()
    render(
      <RadioGroup onValueChange={onValueChange}>
        <RadioGroupItem value="option1" aria-label="Option 1" />
        <RadioGroupItem value="option2" aria-label="Option 2" />
      </RadioGroup>,
    )
    await user.click(screen.getByRole('radio', { name: 'Option 1' }))
    expect(onValueChange.mock.calls[0]?.[0]).toBe('option1')
  })

  it('only one item is checked at a time', async () => {
    const user = userEvent.setup()
    render(
      <RadioGroup>
        <RadioGroupItem value="a" aria-label="A" />
        <RadioGroupItem value="b" aria-label="B" />
      </RadioGroup>,
    )
    await user.click(screen.getByRole('radio', { name: 'A' }))
    await user.click(screen.getByRole('radio', { name: 'B' }))
    expect(screen.getByRole('radio', { name: 'B' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'A' })).not.toBeChecked()
  })

  it('disables items when disabled prop is set', () => {
    render(
      <RadioGroup>
        <RadioGroupItem value="a" aria-label="A" disabled />
      </RadioGroup>,
    )
    expect(screen.getByRole('radio', { name: 'A' })).toHaveAttribute('aria-disabled', 'true')
  })
})
