import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Textarea } from './Textarea'

describe('Textarea', () => {
  it('renders a textarea element', () => {
    render(<Textarea />)
    expect(screen.getByRole('textbox')).toBeInTheDocument()
  })

  it('accepts user input', async () => {
    const user = userEvent.setup()
    render(<Textarea />)
    await user.type(screen.getByRole('textbox'), 'Hello world')
    expect(screen.getByRole('textbox')).toHaveValue('Hello world')
  })

  it('calls onChange with typed value', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<Textarea onChange={onChange} />)
    await user.type(screen.getByRole('textbox'), 'x')
    expect(onChange).toHaveBeenCalled()
  })

  it('is disabled when disabled prop is set', () => {
    render(<Textarea disabled />)
    expect(screen.getByRole('textbox')).toBeDisabled()
  })

  it('sets aria-invalid when hasError is true', () => {
    render(<Textarea hasError />)
    expect(screen.getByRole('textbox')).toHaveAttribute('aria-invalid', 'true')
  })

  it('does not set aria-invalid when hasError is not set', () => {
    render(<Textarea />)
    expect(screen.getByRole('textbox')).not.toHaveAttribute('aria-invalid')
  })

  it('applies error border class when hasError is true', () => {
    render(<Textarea hasError />)
    expect(screen.getByRole('textbox').className).toContain('border-destructive')
  })

  it('passes placeholder to DOM', () => {
    render(<Textarea placeholder="Write a comment…" />)
    expect(screen.getByPlaceholderText('Write a comment…')).toBeInTheDocument()
  })

  it('merges custom className', () => {
    render(<Textarea className="my-textarea" />)
    expect(screen.getByRole('textbox').className).toContain('my-textarea')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Textarea ref={ref} />)
    expect(ref.current).not.toBeNull()
  })
})
