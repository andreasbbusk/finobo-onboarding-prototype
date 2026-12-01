import { fireEvent, render, screen } from '@testing-library/react'
import { FormField, HelperText } from '../FormField/FormField'
import { Label } from '../Label/Label'
import { NumberInput } from './NumberInput'

function renderInput(value: number | null, maxFractionDigits?: number) {
  const onChange = vi.fn()
  render(
    <FormField>
      <Label>Rate</Label>
      <HelperText>From your loan agreement</HelperText>
      <NumberInput
        value={value}
        unit="%"
        min={0}
        max={100}
        maxFractionDigits={maxFractionDigits}
        onChange={onChange}
      />
    </FormField>,
  )
  return { onChange, input: screen.getByRole('textbox') }
}

function type(input: HTMLElement, text: string) {
  fireEvent.focus(input)
  fireEvent.change(input, { target: { value: text } })
  fireEvent.blur(input)
}

describe('NumberInput', () => {
  it('is named by the label and described by the helper text', () => {
    renderInput(null)
    expect(
      screen.getByRole('textbox', { name: 'Rate', description: 'From your loan agreement' }),
    ).toBeInTheDocument()
  })

  it('focuses the input when the unit is tapped', () => {
    const { input } = renderInput(null)
    fireEvent.click(screen.getByText('%'))
    expect(input).toHaveFocus()
  })

  it('shows the value in Danish', () => {
    const { input } = renderInput(648_000)
    expect(input).toHaveValue('648.000')
  })

  it('groups thousands while typing, before blur', () => {
    const onChange = vi.fn()
    render(<NumberInput value={null} unit="kr." min={0} max={50_000_000} onChange={onChange} />)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.change(input, { target: { value: '1000000' } })
    expect(input).toHaveValue('1.000.000')
    expect(onChange).toHaveBeenLastCalledWith(1_000_000)
  })

  it('keeps the caret among the digits when editing mid-value', () => {
    render(<NumberInput value={10_000} unit="kr." min={0} max={50_000_000} onChange={vi.fn()} />)
    const input = screen.getByRole<HTMLInputElement>('textbox')
    fireEvent.focus(input)
    // "5" typed after the "1" of "10.000"
    fireEvent.change(input, { target: { value: '150.000', selectionStart: 2, selectionEnd: 2 } })
    expect(input).toHaveValue('150.000')
    expect(input.selectionStart).toBe(2)
    // "0" typed after "150." makes it 1.500.000; the caret stays after the fourth digit
    fireEvent.change(input, { target: { value: '150.0000', selectionStart: 5, selectionEnd: 5 } })
    expect(input).toHaveValue('1.500.000')
    expect(input.selectionStart).toBe(5)
  })

  it('deletes past a separator in either direction', () => {
    render(<NumberInput value={10_000} unit="kr." min={0} max={50_000_000} onChange={vi.fn()} />)
    const input = screen.getByRole<HTMLInputElement>('textbox')
    fireEvent.focus(input)
    // Delete at "10|.000" removes the separator; the caret steps past it so the next Delete moves on
    fireEvent.input(input, {
      target: { value: '10000', selectionStart: 2, selectionEnd: 2 },
      inputType: 'deleteContentForward',
    })
    expect(input).toHaveValue('10.000')
    expect(input.selectionStart).toBe(3)
    // Backspace at "10.|000" removes the separator; the caret stays after the "10"
    fireEvent.input(input, {
      target: { value: '10000', selectionStart: 2, selectionEnd: 2 },
      inputType: 'deleteContentBackward',
    })
    expect(input).toHaveValue('10.000')
    expect(input.selectionStart).toBe(2)
  })

  it('leaves a pasted number to the browser, which keeps the undo history', () => {
    render(<NumberInput value={null} unit="kr." min={0} max={50_000_000} onChange={vi.fn()} />)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    // fireEvent returns false when the paste was cancelled.
    expect(fireEvent.paste(input, { clipboardData: { getData: () => '1000000' } })).toBe(true)
  })

  it('groups a pasted number', () => {
    const onChange = vi.fn()
    render(<NumberInput value={null} unit="kr." min={0} max={50_000_000} onChange={onChange} />)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.input(input, { target: { value: '1000000' }, inputType: 'insertFromPaste' })
    expect(input).toHaveValue('1.000.000')
    expect(onChange).toHaveBeenLastCalledWith(1_000_000)
  })

  it('drops the space iOS puts before text pasted into a filled field', () => {
    const onChange = vi.fn()
    render(<NumberInput value={1000} unit="kr." min={0} max={50_000_000} onChange={onChange} />)
    const input = screen.getByRole('textbox')
    fireEvent.focus(input)
    fireEvent.input(input, { target: { value: '1.000 25' }, inputType: 'insertFromPaste' })
    expect(input).toHaveValue('100.025')
    expect(onChange).toHaveBeenLastCalledWith(100_025)
  })

  it('reads a Danish decimal', () => {
    const { onChange, input } = renderInput(null, 2)
    type(input, '1,5')
    expect(onChange).toHaveBeenLastCalledWith(1.5)
  })

  it('keeps a typed value within min and max', () => {
    const { onChange, input } = renderInput(null)
    type(input, '250')
    expect(onChange).toHaveBeenLastCalledWith(100)
    expect(input).toHaveValue('100')
  })

  it('keeps an out-of-range figure on screen and does not save it', () => {
    const onChange = vi.fn()
    render(
      <NumberInput
        value={null}
        unit="%"
        min={0}
        max={100}
        rangeError={{
          tooLow: (limit) => `At least ${limit}`,
          tooHigh: (limit) => `At most ${limit}`,
        }}
        onChange={onChange}
      />,
    )
    const input = screen.getByRole('textbox')
    type(input, '250')
    expect(onChange).toHaveBeenLastCalledWith(null)
    expect(input).toHaveValue('250')
    expect(screen.getByRole('alert')).toHaveTextContent('At most 100 %')
  })

  it('reports a cleared field as null', () => {
    const { onChange, input } = renderInput(5)
    type(input, '')
    expect(onChange).toHaveBeenLastCalledWith(null)
  })

  it('shows an error from the form without announcing it', () => {
    render(
      <NumberInput
        value={null}
        unit="%"
        min={0}
        max={100}
        error="Enter the rate."
        onChange={vi.fn()}
      />,
    )
    expect(screen.getByRole('textbox')).toHaveAccessibleErrorMessage('Enter the rate.')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('tells the form when a figure is past the limit', () => {
    const onOutOfRangeChange = vi.fn()
    render(
      <NumberInput
        value={null}
        unit="%"
        min={0}
        max={100}
        rangeError={{
          tooLow: (limit) => `At least ${limit}`,
          tooHigh: (limit) => `At most ${limit}`,
        }}
        onChange={vi.fn()}
        onOutOfRangeChange={onOutOfRangeChange}
      />,
    )
    const input = screen.getByRole('textbox')
    type(input, '250')
    expect(onOutOfRangeChange).toHaveBeenLastCalledWith(true)
    type(input, '12')
    expect(onOutOfRangeChange).toHaveBeenLastCalledWith(false)
  })

  it('keeps a rejected figure when the parent stores null, then takes the next saved value', () => {
    const props = {
      unit: '%',
      min: 0,
      max: 100,
      rangeError: {
        tooLow: (limit: string) => `At least ${limit}`,
        tooHigh: (limit: string) => `At most ${limit}`,
      },
      onChange: vi.fn(),
    }
    const { rerender } = render(<NumberInput {...props} value={5} />)
    const input = screen.getByRole('textbox')
    type(input, '250')
    rerender(<NumberInput {...props} value={null} />)
    expect(input).toHaveValue('250')
    expect(screen.getByRole('alert')).toHaveTextContent('At most 100 %')
    rerender(<NumberInput {...props} value={12} />)
    expect(input).toHaveValue('12')
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})
