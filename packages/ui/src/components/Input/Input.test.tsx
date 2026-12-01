import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Input } from './Input'

describe('Input', () => {
  it('renders an input element', () => {
    render(<Input />)
    expect(screen.getByRole('textbox')).toBeInTheDocument()
  })

  it('accepts user input', async () => {
    const user = userEvent.setup()
    render(<Input />)
    await user.type(screen.getByRole('textbox'), 'hello')
    expect(screen.getByRole('textbox')).toHaveValue('hello')
  })

  it('calls onChange with typed value', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    render(<Input onChange={onChange} />)
    await user.type(screen.getByRole('textbox'), 'a')
    expect(onChange).toHaveBeenCalled()
  })

  it('is disabled when disabled prop is set', () => {
    render(<Input disabled />)
    expect(screen.getByRole('textbox')).toBeDisabled()
  })

  it('sets aria-invalid when hasError is true', () => {
    render(<Input hasError />)
    expect(screen.getByRole('textbox')).toHaveAttribute('aria-invalid', 'true')
  })

  it('does not set aria-invalid when hasError is false/undefined', () => {
    render(<Input />)
    expect(screen.getByRole('textbox')).not.toHaveAttribute('aria-invalid')
  })

  it('applies error border class when hasError is true', () => {
    render(<Input hasError />)
    expect(screen.getByRole('textbox').className).toContain('border-destructive')
  })

  it('renders startAdornment', () => {
    render(<Input startAdornment={<span data-testid="start-icon" />} />)
    expect(screen.getByTestId('start-icon')).toBeInTheDocument()
  })

  it('renders endAdornment', () => {
    render(<Input endAdornment={<span data-testid="end-icon" />} />)
    expect(screen.getByTestId('end-icon')).toBeInTheDocument()
  })

  it('applies left padding class when startAdornment is present', () => {
    render(<Input startAdornment={<span />} />)
    expect(screen.getByRole('textbox').className).toContain('pl-9')
  })

  it('applies right padding class when endAdornment is present', () => {
    render(<Input endAdornment={<span />} />)
    expect(screen.getByRole('textbox').className).toContain('pr-9')
  })

  it('merges custom className', () => {
    render(<Input className="my-input" />)
    expect(screen.getByRole('textbox').className).toContain('my-input')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Input ref={ref} />)
    expect(ref.current).not.toBeNull()
  })

  it('passes placeholder to DOM', () => {
    render(<Input placeholder="Enter email" />)
    expect(screen.getByPlaceholderText('Enter email')).toBeInTheDocument()
  })
})
