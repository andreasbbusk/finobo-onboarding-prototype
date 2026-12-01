import { render, screen } from '@testing-library/react'
import { EmptyState } from './EmptyState'

describe('EmptyState', () => {
  it('renders required title', () => {
    render(<EmptyState title="No results" />)
    expect(screen.getByText('No results')).toBeInTheDocument()
  })

  it('renders description when provided', () => {
    render(<EmptyState title="Empty" description="Try adjusting your filters." />)
    expect(screen.getByText('Try adjusting your filters.')).toBeInTheDocument()
  })

  it('does not render description when omitted', () => {
    render(<EmptyState title="Empty" />)
    expect(screen.queryByText(/try/i)).not.toBeInTheDocument()
  })

  it('renders icon when provided', () => {
    render(<EmptyState title="Empty" icon={<svg data-testid="icon" />} />)
    expect(screen.getByTestId('icon')).toBeInTheDocument()
  })

  it('does not render icon slot when omitted', () => {
    const { container } = render(<EmptyState title="Empty" />)
    expect(container.querySelector('.rounded-pill')).not.toBeInTheDocument()
  })

  it('renders action when provided', () => {
    render(<EmptyState title="Empty" action={<button type="button">Create new</button>} />)
    expect(screen.getByRole('button', { name: 'Create new' })).toBeInTheDocument()
  })

  it('merges custom className', () => {
    render(<EmptyState title="Empty" className="my-class" data-testid="es" />)
    expect(screen.getByTestId('es').className).toContain('my-class')
  })
})
