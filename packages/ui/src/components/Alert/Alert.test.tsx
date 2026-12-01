import { render, screen } from '@testing-library/react'
import { Alert, AlertDescription, AlertTitle } from './Alert'

describe('Alert', () => {
  it('renders with role alert', () => {
    render(<Alert>Something happened</Alert>)
    expect(screen.getByRole('alert')).toBeInTheDocument()
  })

  it('renders children', () => {
    render(<Alert>Alert message</Alert>)
    expect(screen.getByText('Alert message')).toBeInTheDocument()
  })

  it('applies default variant', () => {
    render(<Alert data-testid="alert">Content</Alert>)
    expect(screen.getByTestId('alert').className).toContain('bg-card')
  })

  it('applies destructive variant', () => {
    render(
      <Alert variant="destructive" data-testid="alert">
        Error
      </Alert>,
    )
    expect(screen.getByTestId('alert').className).toContain('bg-destructive')
  })

  it('applies success variant', () => {
    render(
      <Alert variant="success" data-testid="alert">
        OK
      </Alert>,
    )
    expect(screen.getByTestId('alert').className).toContain('bg-success')
  })

  it('applies warning variant', () => {
    render(
      <Alert variant="warning" data-testid="alert">
        Caution
      </Alert>,
    )
    expect(screen.getByTestId('alert').className).toContain('bg-warning')
  })

  it('merges custom className', () => {
    render(<Alert className="extra">Content</Alert>)
    expect(screen.getByRole('alert').className).toContain('extra')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Alert ref={ref}>Content</Alert>)
    expect(ref.current).not.toBeNull()
  })
})

describe('AlertTitle', () => {
  it('renders as h5', () => {
    render(<AlertTitle>Title</AlertTitle>)
    expect(screen.getByText('Title').tagName).toBe('H5')
  })
})

describe('AlertDescription', () => {
  it('renders children', () => {
    render(<AlertDescription>Description text</AlertDescription>)
    expect(screen.getByText('Description text')).toBeInTheDocument()
  })
})

describe('Alert composition', () => {
  it('renders title and description together', () => {
    render(
      <Alert>
        <AlertTitle>Heads up</AlertTitle>
        <AlertDescription>Check your inbox.</AlertDescription>
      </Alert>,
    )
    expect(screen.getByText('Heads up')).toBeInTheDocument()
    expect(screen.getByText('Check your inbox.')).toBeInTheDocument()
  })
})
