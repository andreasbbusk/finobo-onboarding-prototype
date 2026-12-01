import { render, screen } from '@testing-library/react'
import { Badge } from './Badge'

describe('Badge', () => {
  it('renders children', () => {
    render(<Badge>New</Badge>)
    expect(screen.getByText('New')).toBeInTheDocument()
  })

  it('renders as a span', () => {
    render(<Badge>Label</Badge>)
    expect(screen.getByText('Label').tagName).toBe('SPAN')
  })

  it('applies default variant classes', () => {
    render(<Badge>Default</Badge>)
    const el = screen.getByText('Default')
    expect(el.className).toContain('bg-secondary')
  })

  it('applies primary variant', () => {
    render(<Badge variant="primary">Primary</Badge>)
    expect(screen.getByText('Primary').className).toContain('bg-primary')
  })

  it('applies destructive variant', () => {
    render(<Badge variant="destructive">Error</Badge>)
    expect(screen.getByText('Error').className).toContain('bg-destructive')
  })

  it('applies muted variant', () => {
    render(<Badge variant="muted">Muted</Badge>)
    expect(screen.getByText('Muted').className).toContain('bg-muted')
  })

  it('applies success variant', () => {
    render(<Badge variant="success">Done</Badge>)
    expect(screen.getByText('Done').className).toContain('bg-success')
  })

  it('merges custom className', () => {
    render(<Badge className="custom-class">Badge</Badge>)
    expect(screen.getByText('Badge').className).toContain('custom-class')
  })

  it('passes through HTML attributes', () => {
    render(<Badge data-testid="badge-el">Test</Badge>)
    expect(screen.getByTestId('badge-el')).toBeInTheDocument()
  })
})
