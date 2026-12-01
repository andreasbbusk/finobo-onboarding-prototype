import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { OtpInput } from './OtpInput'

function Harness({
  length,
  onComplete,
  disabled,
}: {
  length: number
  onComplete?: (value: string) => void
  disabled?: boolean
}) {
  const [value, setValue] = useState('')
  return (
    <OtpInput
      label="Code"
      length={length}
      value={value}
      onChange={setValue}
      onComplete={onComplete}
      disabled={disabled}
    />
  )
}

function renderOtp(length: number) {
  const onComplete = vi.fn()
  render(<Harness length={length} onComplete={onComplete} />)
  return onComplete
}

function digit(box: HTMLElement) {
  if (!(box instanceof HTMLInputElement)) throw new Error('expected an input')
  return box.value
}

function boxAt(index: number) {
  const box = screen.getAllByRole('textbox')[index]
  if (!box) throw new Error(`expected a box at ${index}`)
  return box
}

function firstBox() {
  return boxAt(0)
}

describe('OtpInput', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('names the first box with the label and the rest by position', () => {
    renderOtp(8)
    const boxes = screen.getAllByRole('textbox')
    expect(boxes).toHaveLength(8)
    expect(boxes[0]).toHaveAccessibleName('Code')
    expect(boxes[0]).toHaveClass('leading-none')
    expect(boxes[1]).toHaveAccessibleName('Code 2')
    expect(boxes[7]).toHaveAccessibleName('Code 8')
  })

  it('offers a numeric keyboard and the SMS code on the first box', () => {
    renderOtp(6)
    expect(firstBox()).toHaveAttribute('inputmode', 'numeric')
    expect(firstBox()).toHaveAttribute('autocomplete', 'one-time-code')
  })

  it('fills every box from a paste and reports the full code', async () => {
    const onComplete = renderOtp(6)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.paste('123456')
    expect(screen.getAllByRole('textbox').map(digit)).toEqual(['1', '2', '3', '4', '5', '6'])
    expect(onComplete).toHaveBeenCalledWith('123456', expect.anything())
  })

  it('drops letters', async () => {
    const onComplete = renderOtp(4)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.keyboard('1a2b34')
    expect(onComplete).toHaveBeenCalledWith('1234', expect.anything())
  })

  it('reports a full code again when a digit is typed over', async () => {
    const onComplete = renderOtp(4)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.keyboard('1111')
    expect(onComplete).toHaveBeenCalledTimes(1)
    await user.click(boxAt(0))
    await user.keyboard('2')
    expect(onComplete).toHaveBeenCalledTimes(2)
    expect(onComplete).toHaveBeenLastCalledWith('2111')
  })

  it('reports a pasted replacement once', async () => {
    const onComplete = renderOtp(4)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.paste('1111')
    await user.click(firstBox())
    await user.paste('2222')
    expect(onComplete).toHaveBeenCalledTimes(2)
    expect(onComplete).toHaveBeenLastCalledWith('2222', expect.anything())
  })

  it('marks every box invalid and describes the field by the message when rejected', () => {
    render(
      <OtpInput
        label="Code"
        length={4}
        value=""
        onChange={() => {}}
        verdict={{ kind: 'rejected', message: 'Wrong code' }}
      />,
    )
    for (const box of screen.getAllByRole('textbox')) {
      expect(box).toHaveAttribute('aria-invalid', 'true')
      expect(box).not.toHaveClass('border-success')
    }
    expect(screen.getByRole('group', { name: 'Code' })).toHaveAccessibleDescription('Wrong code')
  })

  it('colours every box as accepted and leaves them valid', () => {
    render(
      <OtpInput
        label="Code"
        length={4}
        value="1234"
        onChange={() => {}}
        verdict={{ kind: 'accepted' }}
      />,
    )
    for (const box of screen.getAllByRole('textbox')) {
      expect(box).toHaveClass('border-success')
      expect(box).not.toHaveAttribute('aria-invalid', 'true')
    }
  })

  it('keeps the caret when Backspace clears the last digit', async () => {
    renderOtp(4)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.keyboard('1{Backspace}')
    expect(screen.getAllByRole('textbox').map(digit)).toEqual(['', '', '', ''])
    expect(firstBox()).toHaveFocus()
  })

  it('clears the whole code on Cmd/Ctrl+Backspace and keeps the caret in the first box', async () => {
    renderOtp(4)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.paste('1234')
    await user.keyboard('{Control>}{Backspace}{/Control}')
    expect(screen.getAllByRole('textbox').map(digit)).toEqual(['', '', '', ''])
    expect(firstBox()).toHaveFocus()
  })

  it('sends a tap past the code to the first empty box', async () => {
    renderOtp(6)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.keyboard('12')
    boxAt(2).blur()
    await user.click(boxAt(5))
    expect(boxAt(2)).toHaveFocus()
  })

  it('lets a tap pick a filled box to correct it', async () => {
    renderOtp(6)
    const user = userEvent.setup()
    await user.click(firstBox())
    await user.keyboard('123')
    await user.click(boxAt(1))
    expect(boxAt(1)).toHaveFocus()
  })

  describe('when the code is cleared from outside', () => {
    function Controlled({ value }: { value: string }) {
      return <OtpInput label="Code" length={4} value={value} onChange={() => {}} />
    }

    it('blurs a focused box so the next tap can raise the keyboard', async () => {
      const { rerender } = render(<Controlled value="1234" />)
      boxAt(3).focus()
      rerender(<Controlled value="" />)
      expect(document.body).toHaveFocus()
      const user = userEvent.setup()
      await user.click(boxAt(3))
      expect(firstBox()).toHaveFocus()
    })

    it('leaves focus alone if it was elsewhere', () => {
      const { rerender } = render(<Controlled value="1234" />)
      rerender(<Controlled value="" />)
      expect(document.body).toHaveFocus()
    })
  })

  it('does not block submit while the code is partial', () => {
    const onSubmit = vi.fn((event: { preventDefault(): void }) => {
      event.preventDefault()
    })
    render(
      <form onSubmit={onSubmit}>
        <OtpInput label="Code" length={4} value="1" onChange={() => {}} />
        <button type="submit">Send</button>
      </form>,
    )
    const form = screen.getByRole('button', { name: 'Send' }).closest('form')
    if (!(form instanceof HTMLFormElement)) throw new Error('expected a form')
    expect(form.checkValidity()).toBe(true)
    form.requestSubmit()
    expect(onSubmit).toHaveBeenCalled()
  })

  it('disables every box', () => {
    render(<Harness length={4} disabled />)
    for (const box of screen.getAllByRole('textbox')) {
      expect(box).toBeDisabled()
    }
  })

  it('pulses the boxes and announces the check only after 200 ms', () => {
    vi.useFakeTimers()
    render(
      <OtpInput
        label="Code"
        length={4}
        value="1234"
        onChange={() => {}}
        pending
        pendingLabel="Tjekker koden"
      />,
    )
    const [first] = screen.getAllByRole('textbox')

    expect(first).not.toHaveClass('motion-safe:animate-otp-checking')
    expect(screen.getByRole('status')).toHaveTextContent('')
    act(() => {
      vi.advanceTimersByTime(200)
    })
    expect(first).toHaveClass('motion-safe:animate-otp-checking')
    expect(screen.getByRole('status')).toHaveTextContent('Tjekker koden')
  })
})
