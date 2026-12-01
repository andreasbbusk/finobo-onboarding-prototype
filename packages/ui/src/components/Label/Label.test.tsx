import { render, screen } from '@testing-library/react'
import { Label } from './Label'

describe('Label', () => {
  it('renders text', () => {
    render(<Label>Email address</Label>)
    expect(screen.getByText('Email address')).toBeInTheDocument()
  })

  it('renders as label element', () => {
    render(<Label>Username</Label>)
    expect(screen.getByText('Username').tagName).toBe('LABEL')
  })

  it('wires to input via htmlFor', () => {
    render(
      <>
        <Label htmlFor="email">Email</Label>
        <input id="email" />
      </>,
    )
    expect(screen.getByLabelText('Email')).toBeInTheDocument()
  })

  it('renders required asterisk when required prop is set', () => {
    render(<Label required>Password</Label>)
    expect(screen.getByText('*')).toBeInTheDocument()
  })

  it('does not render asterisk when required is not set', () => {
    render(<Label>Password</Label>)
    expect(screen.queryByText('*')).not.toBeInTheDocument()
  })

  it('merges custom className', () => {
    render(<Label className="my-label">Name</Label>)
    expect(screen.getByText('Name').className).toContain('my-label')
  })
})
