import { render, screen } from '@testing-library/react'
import { Skeleton } from './Skeleton'

describe('Skeleton', () => {
  it('renders', () => {
    render(<Skeleton data-testid="skeleton" />)
    expect(screen.getByTestId('skeleton')).toBeInTheDocument()
  })

  it('is hidden from assistive technology', () => {
    render(<Skeleton data-testid="skeleton" />)
    expect(screen.getByTestId('skeleton')).toHaveAttribute('aria-hidden')
  })

  it('has animate-pulse class', () => {
    render(<Skeleton data-testid="skeleton" />)
    expect(screen.getByTestId('skeleton').className).toContain('animate-pulse')
  })

  it('merges custom className', () => {
    render(<Skeleton className="h-10 w-full" data-testid="skeleton" />)
    const el = screen.getByTestId('skeleton')
    expect(el.className).toContain('h-10')
    expect(el.className).toContain('w-full')
  })
})
