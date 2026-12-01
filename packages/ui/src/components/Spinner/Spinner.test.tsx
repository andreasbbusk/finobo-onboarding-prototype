import { render, screen } from '@testing-library/react'
import { Spinner } from './Spinner'

describe('Spinner', () => {
  it('renders with role=status', () => {
    render(<Spinner />)
    expect(screen.getByRole('status')).toBeInTheDocument()
  })

  it('renders default accessible label', () => {
    render(<Spinner />)
    expect(screen.getByText('Loading…')).toBeInTheDocument()
  })

  it('renders custom label', () => {
    render(<Spinner label="Saving…" />)
    expect(screen.getByText('Saving…')).toBeInTheDocument()
  })

  it('applies md size class by default', () => {
    render(<Spinner data-testid="spinner" />)
    const inner = screen.getByRole('status').querySelector('span:not(.sr-only)')
    expect(inner?.className).toContain('h-6')
    expect(inner?.className).toContain('w-6')
  })

  it('applies sm size classes', () => {
    render(<Spinner size="sm" />)
    const inner = screen.getByRole('status').querySelector('span:not(.sr-only)')
    expect(inner?.className).toContain('h-4')
  })

  it('applies lg size classes', () => {
    render(<Spinner size="lg" />)
    const inner = screen.getByRole('status').querySelector('span:not(.sr-only)')
    expect(inner?.className).toContain('h-8')
  })

  it('merges custom className onto the inner spinner span', () => {
    render(<Spinner className="text-red-500" />)
    const inner = screen.getByRole('status').querySelector('span:not(.sr-only)')
    expect(inner?.className).toContain('text-red-500')
  })
})
