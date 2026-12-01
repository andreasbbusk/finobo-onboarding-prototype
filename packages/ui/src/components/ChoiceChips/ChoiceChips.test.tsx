import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { ChoiceChips } from './ChoiceChips'

const OPTIONS = [
  { value: 'house', label: 'House' },
  { value: 'flat', label: 'Flat' },
] as const

function renderChips(value: string | null) {
  const onChange = vi.fn()
  render(
    <ChoiceChips
      label="Type"
      description="Found in BBR"
      options={OPTIONS}
      value={value}
      onChange={onChange}
    />,
  )
  return onChange
}

describe('ChoiceChips', () => {
  it('renders a described group with the value checked', () => {
    renderChips('flat')
    expect(
      screen.getByRole('group', { name: 'Type', description: 'Found in BBR' }),
    ).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Flat' })).toBeChecked()
    expect(screen.getByRole('radio', { name: 'House' })).not.toBeChecked()
  })

  it('reports the picked option', async () => {
    const onChange = renderChips(null)
    await userEvent.setup().click(screen.getByText('House'))
    expect(onChange).toHaveBeenCalledWith('house')
  })

  it('never reports a disabled option', async () => {
    const onChange = vi.fn()
    render(
      <ChoiceChips
        label="Type"
        variant="tiles"
        options={[OPTIONS[0], { ...OPTIONS[1], disabled: true }]}
        value={null}
        onChange={onChange}
      />,
    )
    const user = userEvent.setup()
    await user.click(screen.getByText('Flat'))
    await user.click(screen.getByText('House'))
    expect(onChange.mock.calls).toEqual([['house']])
  })

  it('adds and removes options when multiple', async () => {
    const onChange = vi.fn()
    render(
      <ChoiceChips label="Type" multiple options={OPTIONS} value={['house']} onChange={onChange} />,
    )
    const user = userEvent.setup()
    expect(screen.getByRole('checkbox', { name: 'House' })).toBeChecked()
    await user.click(screen.getByText('Flat'))
    await user.click(screen.getByText('House'))
    expect(onChange.mock.calls).toEqual([[['house', 'flat']], [[]]])
  })

  it('keeps two groups on one page apart', async () => {
    function Group({ label, initial }: { label: string; initial: string | null }) {
      const [value, setValue] = useState(initial)
      return <ChoiceChips label={label} options={OPTIONS} value={value} onChange={setValue} />
    }
    render(
      <>
        <Group label="first" initial={null} />
        <Group label="second" initial="house" />
      </>,
    )
    const user = userEvent.setup()
    const first = screen.getByRole('group', { name: 'first' })
    const second = screen.getByRole('group', { name: 'second' })
    await user.click(within(first).getByText('House'))
    await user.click(within(second).getByText('Flat'))
    await user.click(within(first).getByText('Flat'))
    expect(within(first).getByRole('radio', { name: 'Flat' })).toBeChecked()
    expect(within(second).getByRole('radio', { name: 'Flat' })).toBeChecked()
  })

  it('marks the group invalid and reads the error with it', () => {
    render(
      <ChoiceChips
        label="Type"
        description="Found in BBR"
        error="Pick a type."
        options={OPTIONS}
        value={null}
        onChange={vi.fn()}
      />,
    )
    expect(
      screen.getByRole('group', { name: 'Type', description: 'Found in BBR Pick a type.' }),
    ).toBeInTheDocument()
    expect(screen.getByRole('radiogroup')).toHaveAttribute('aria-invalid', 'true')
  })
})
