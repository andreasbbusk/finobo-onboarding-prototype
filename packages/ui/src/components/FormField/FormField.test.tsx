import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Input } from '../Input/Input'
import { Label } from '../Label/Label'
import { Textarea } from '../Textarea/Textarea'
import { ErrorText, FormField, HelperText } from './FormField'

describe('FormField', () => {
  it('renders children', () => {
    render(
      <FormField>
        <Input />
      </FormField>,
    )
    expect(screen.getByRole('textbox')).toBeInTheDocument()
  })

  it('renders as a div', () => {
    render(<FormField data-testid="ff">Content</FormField>)
    expect(screen.getByTestId('ff').tagName).toBe('DIV')
  })

  it('merges custom className', () => {
    render(
      <FormField className="extra" data-testid="ff">
        Content
      </FormField>,
    )
    expect(screen.getByTestId('ff').className).toContain('extra')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<FormField ref={ref}>Content</FormField>)
    expect(ref.current).not.toBeNull()
  })
})

describe('HelperText', () => {
  it('renders helper text', () => {
    render(<HelperText>Use 8+ characters</HelperText>)
    expect(screen.getByText('Use 8+ characters')).toBeInTheDocument()
  })

  it('does not have role=alert', () => {
    render(<HelperText>Helper</HelperText>)
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('ErrorText', () => {
  it('renders error text', () => {
    render(<ErrorText>This field is required</ErrorText>)
    expect(screen.getByText('This field is required')).toBeInTheDocument()
  })

  it('has role=alert for accessibility', () => {
    render(<ErrorText>Error</ErrorText>)
    expect(screen.getByRole('alert')).toBeInTheDocument()
  })
})

describe('FormField composition', () => {
  it('labels and describes the control without ids from the caller', () => {
    render(
      <FormField invalid>
        <Label>Email</Label>
        <Input />
        <HelperText>We won't share your email.</HelperText>
        <ErrorText>Invalid email address.</ErrorText>
      </FormField>,
    )
    const input = screen.getByLabelText('Email')
    expect(input).toHaveAccessibleDescription("We won't share your email. Invalid email address.")
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByRole('alert')).toHaveTextContent('Invalid email address.')
  })

  it('keeps an id the caller gives the control', () => {
    render(
      <FormField>
        <Label>Name</Label>
        <Input id="name" />
      </FormField>,
    )
    expect(screen.getByLabelText('Name')).toHaveAttribute('id', 'name')
  })

  it('describes a textarea too', () => {
    render(
      <FormField>
        <Label>Message</Label>
        <Textarea />
        <HelperText>At least 20 characters.</HelperText>
      </FormField>,
    )
    expect(screen.getByLabelText('Message')).toHaveAccessibleDescription('At least 20 characters.')
  })

  it('keeps an id the caller gives a textarea', () => {
    render(
      <FormField>
        <Label>Message</Label>
        <Textarea id="message" />
      </FormField>,
    )
    expect(screen.getByLabelText('Message')).toHaveAttribute('id', 'message')
  })

  it('leaves invalidity to the app when Enter fails native validation', async () => {
    render(
      <FormField>
        <Label>Email</Label>
        <Input type="email" />
      </FormField>,
    )
    const input = screen.getByLabelText('Email')
    await userEvent.type(input, 'foo{Enter}')
    expect(input).not.toHaveAttribute('aria-invalid')
  })
})
