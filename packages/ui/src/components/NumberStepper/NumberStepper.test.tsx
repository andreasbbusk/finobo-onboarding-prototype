import { fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { NumberStepper } from './NumberStepper'

const SIZE = { step: 5, min: 20, max: 1_000 }

function renderStepper(value: number) {
  const onChange = vi.fn()
  render(
    <NumberStepper
      label="Size"
      value={value}
      unit="m²"
      {...SIZE}
      placeholder="Missing"
      decreaseLabel="Smaller"
      increaseLabel="Larger"
      onChange={onChange}
    />,
  )
  return onChange
}

async function click(name: string) {
  await userEvent.setup().click(screen.getByRole('button', { name }))
}

describe('NumberStepper', () => {
  it('reads the description out with the field', () => {
    render(
      <NumberStepper
        label="Size"
        description="Weighted floor area"
        value={85}
        unit="m²"
        {...SIZE}
        placeholder="Missing"
        decreaseLabel="Smaller"
        increaseLabel="Larger"
        onChange={vi.fn()}
      />,
    )
    expect(screen.getByRole('textbox')).toHaveAccessibleDescription('Weighted floor area')
  })

  it('lands an off-grid value on the next step in either direction', async () => {
    const onChange = renderStepper(87)
    await click('Smaller')
    await click('Larger')
    expect(onChange.mock.calls).toEqual([[85], [90]])
  })

  it('moves a full step from a value already on the grid', async () => {
    const onChange = renderStepper(85)
    await click('Smaller')
    await click('Larger')
    expect(onChange.mock.calls).toEqual([[80], [90]])
  })

  it('stays within min and max', async () => {
    const onChange = renderStepper(22)
    await click('Smaller')
    expect(onChange).toHaveBeenCalledWith(20)
  })

  it('disables a button at its bound', () => {
    renderStepper(1_000)
    expect(screen.getByRole('button', { name: 'Larger' })).toBeDisabled()
  })

  it('clamps a typed value to the range on blur', () => {
    const onChange = renderStepper(100)
    const input = screen.getByRole('textbox')
    // user-event treats the focus select() as permanent and replaces it on every key.
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '5000' } })
    fireEvent.blur(input)
    expect(onChange).toHaveBeenCalledWith(1_000)
  })

  it('commits an in-range typed value before blur, and waits for blur outside the range', () => {
    const onChange = renderStepper(100)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '95' } })
    expect(onChange).toHaveBeenLastCalledWith(95)
    fireEvent.change(input, { target: { value: '9' } })
    expect(onChange).toHaveBeenCalledTimes(1)
  })

  it('groups the typed text and sizes the field to it', () => {
    renderStepper(100)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '213321' } })
    expect(input.previousElementSibling).toHaveTextContent('213.321')
    fireEvent.blur(input)
    expect(input.previousElementSibling).toHaveTextContent('100')
  })

  it('sizes an emptied field to the placeholder', () => {
    renderStepper(100)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '' } })
    expect(input.previousElementSibling).toHaveTextContent('Missing')
  })

  it('caps the typed text at the length of the formatted max', () => {
    renderStepper(100)
    expect(screen.getByRole('textbox')).toHaveAttribute('maxLength', '5')
  })

  it('commits an arrow-key step and sizes the field to it', () => {
    const onChange = renderStepper(995)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.keyDown(input, { key: 'ArrowUp' })
    expect(onChange).toHaveBeenCalledWith(1_000)
  })

  it('snaps an arrow key to the grid the buttons use', () => {
    const onChange = renderStepper(497)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.keyDown(input, { key: 'ArrowUp' })
    expect(onChange).toHaveBeenLastCalledWith(500)
  })

  it('moves Shift+arrow by one step like the buttons', () => {
    const onChange = renderStepper(982)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.keyDown(input, { key: 'ArrowUp', shiftKey: true })
    expect(onChange).toHaveBeenLastCalledWith(985)
  })

  it('sizes the field to a paste Base UI writes itself', () => {
    renderStepper(100)
    const input = screen.getByRole<HTMLInputElement>('textbox')
    fireEvent.focus(input)
    input.setSelectionRange(0, input.value.length)
    fireEvent.paste(input, { clipboardData: { getData: () => '250,5' } })
    expect(input.previousElementSibling).toHaveTextContent('250,5')
  })

  it('keeps every digit of a grouped paste longer than maxLength', () => {
    const onChange = renderStepper(100)
    const input = screen.getByRole<HTMLInputElement>('textbox')
    fireEvent.focus(input)
    input.setSelectionRange(0, input.value.length)
    fireEvent.paste(input, { clipboardData: { getData: () => ' 1.000' } })
    expect(input).toHaveValue('1.000')
    expect(input.previousElementSibling).toHaveTextContent('1.000')
    fireEvent.blur(input)
    expect(onChange).toHaveBeenCalledWith(1_000)
  })

  it('reports a cleared field as null', () => {
    const onChange = renderStepper(100)
    fireEvent.change(screen.getByRole('textbox'), { target: { value: '' } })
    expect(onChange).toHaveBeenLastCalledWith(null)
  })

  it('drops a paste whose regrouped text is longer than maxLength', () => {
    renderStepper(100)
    const input = screen.getByRole<HTMLInputElement>('textbox')
    fireEvent.focus(input)
    input.setSelectionRange(0, input.value.length)
    fireEvent.paste(input, { clipboardData: { getData: () => '123456789' } })
    expect(input).toHaveValue('100')
  })

  it('names the group and the field after the label', () => {
    renderStepper(100)
    expect(screen.getByRole('group', { name: 'Size' })).toBeInTheDocument()
    expect(screen.getByRole('textbox', { name: 'Size m²' })).toBeInTheDocument()
  })

  it('locks the field and both buttons when disabled', () => {
    render(
      <NumberStepper
        label="Size"
        value={null}
        unit="m²"
        {...SIZE}
        placeholder="Missing"
        decreaseLabel="Smaller"
        increaseLabel="Larger"
        disabled
        onChange={vi.fn()}
      />,
    )
    expect(screen.getByRole('textbox')).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Smaller' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Larger' })).toBeDisabled()
  })
})
