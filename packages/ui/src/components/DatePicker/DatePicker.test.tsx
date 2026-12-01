import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { enUS } from 'react-day-picker/locale'
import { DatePicker, type DatePickerProps } from './DatePicker'

function ControlledDatePicker({
  initial,
  onChange,
  ...props
}: { initial?: Date } & Omit<DatePickerProps, 'value'>) {
  const [value, setValue] = useState<Date | null | undefined>(initial)
  return (
    <>
      <DatePicker
        aria-label="Dato"
        value={value}
        onChange={(date) => {
          setValue(date)
          onChange?.(date)
        }}
        {...props}
      />
      <button type="button" onClick={() => setValue(undefined)}>
        Nulstil
      </button>
      <button type="button" onClick={() => setValue(new Date(2026, 11, 1))}>
        1. december
      </button>
    </>
  )
}

describe('DatePicker', () => {
  it('calls onChange when a numeric date is typed', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<ControlledDatePicker onChange={onChange} />)

    await user.type(screen.getByRole('textbox', { name: 'Dato' }), '6.10.2026')

    const date = onChange.mock.lastCall?.[0] as Date
    expect(date.getFullYear()).toBe(2026)
    expect(date.getMonth()).toBe(9)
    expect(date.getDate()).toBe(6)
  })

  it('drops letters and asks for a numeric keyboard', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, '6a.b1')

    expect(field).toHaveValue('6/1')
    expect(field).toHaveAttribute('inputmode', 'numeric')
    expect(field).toHaveAttribute('maxlength', '10')
  })

  it('writes the slashes while digits are typed', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<ControlledDatePicker onChange={onChange} />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, '06102026')

    expect(field).toHaveValue('06/10/2026')
    expect((onChange.mock.lastCall?.[0] as Date).getDate()).toBe(6)
  })

  it('writes a short typed date in full when the field is left', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, '6.1.2026')
    await user.tab()

    expect(field).toHaveValue('06/01/2026')
  })

  it('moves the caret over a slash instead of deleting it', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, '{Backspace}', { initialSelectionStart: 3, initialSelectionEnd: 3 })

    expect(field).toHaveValue('06/10/2026')
    expect(field).toHaveProperty('selectionStart', 2)
  })

  it('keeps the caret in place when a digit is typed in the middle', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, '{Backspace}', { initialSelectionStart: 2, initialSelectionEnd: 2 })
    await user.type(field, '5', { initialSelectionStart: 1, initialSelectionEnd: 1 })

    expect(field).toHaveValue('05/10/2026')
    expect(field).toHaveProperty('selectionStart', 2)
  })

  it('opens the calendar from the icon and writes the picked day', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} />)

    expect(screen.getByRole('textbox', { name: 'Dato' })).toHaveValue('06/10/2026')
    expect(screen.getByRole('button', { name: 'Vælg dato' }).className).toContain('size-6')
    await user.click(screen.getByRole('button', { name: 'Vælg dato' }))
    await user.click(screen.getByRole('button', { name: /onsdag den 7\. oktober 2026$/ }))

    expect(screen.getByRole('textbox', { name: 'Dato' })).toHaveValue('07/10/2026')
  })

  it('keeps the date when the selected day is clicked again', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} />)

    await user.click(screen.getByRole('button', { name: 'Vælg dato' }))
    await user.click(screen.getByRole('button', { name: /6\. oktober 2026, valgt$/ }))

    expect(screen.getByRole('textbox', { name: 'Dato' })).toHaveValue('06/10/2026')
  })

  it.each([
    ['cut short', '{Backspace}{Backspace}', '06/10/20'],
    ['replaced with an impossible day', '{Control>}a{/Control}31.02.2026', '31/02/2026'],
  ])('reports null when a set date is %s', async (_case, keys, shown) => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} onChange={onChange} />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, keys)
    await user.tab()

    expect(onChange).toHaveBeenLastCalledWith(null)
    expect(field).toHaveValue(shown)
  })

  it('reports undefined when the text is cleared', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} onChange={onChange} />)

    await user.clear(screen.getByRole('textbox', { name: 'Dato' }))

    expect(onChange).toHaveBeenLastCalledWith(undefined)
  })

  it.each([
    ['resets the value', 'Nulstil', ''],
    ['sets another date', '1. december', '01/12/2026'],
  ])('replaces unreadable text when the parent %s', async (_case, button, shown) => {
    const user = userEvent.setup()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} />)
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.type(field, '{Backspace}{Backspace}')
    await user.click(screen.getByRole('button', { name: button }))

    expect(field).toHaveValue(shown)
  })

  it('leaves a typed date outside disabledDays for the form to validate', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(
      <ControlledDatePicker onChange={onChange} disabledDays={{ before: new Date(2026, 9, 1) }} />,
    )

    await user.type(screen.getByRole('textbox', { name: 'Dato' }), '15/09/2026')

    expect(onChange).toHaveBeenLastCalledWith(new Date(2026, 8, 15))
  })

  it('focuses the selected day when ArrowDown opens the calendar', async () => {
    const user = userEvent.setup()
    render(<ControlledDatePicker initial={new Date(2026, 9, 6)} />)

    await user.type(screen.getByRole('textbox', { name: 'Dato' }), '{ArrowDown}')

    expect(
      await screen.findByRole('button', { name: /tirsdag den 6\. oktober 2026, valgt$/ }),
    ).toHaveFocus()
  })

  it('forwards form props to the input', async () => {
    const user = userEvent.setup()
    const onBlur = vi.fn()
    const onFocus = vi.fn()
    render(
      <DatePicker
        aria-label="Dato"
        value={undefined}
        aria-describedby="date-error"
        name="birthDate"
        required
        onBlur={onBlur}
        onFocus={onFocus}
      />,
    )
    const field = screen.getByRole('textbox', { name: 'Dato' })

    await user.click(field)
    await user.tab()

    expect(field).toHaveAttribute('aria-describedby', 'date-error')
    expect(field).toHaveAttribute('name', 'birthDate')
    expect(field).toBeRequired()
    expect(onFocus).toHaveBeenCalledOnce()
    expect(onBlur).toHaveBeenCalledOnce()
  })

  it('takes the calendar language from locale and openCalendarLabel', async () => {
    const user = userEvent.setup()
    render(
      <DatePicker
        aria-label="Date"
        value={undefined}
        locale={enUS}
        openCalendarLabel="Choose date"
      />,
    )

    await user.click(screen.getByRole('button', { name: 'Choose date' }))

    expect(screen.getByRole('combobox', { name: 'Choose the Month' })).toBeInTheDocument()
  })
})
