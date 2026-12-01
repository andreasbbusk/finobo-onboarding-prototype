import { render, screen } from '@testing-library/react'
import { Surface } from './Surface'

describe('Surface', () => {
  it('renders children', () => {
    render(<Surface>Content</Surface>)
    expect(screen.getByText('Content')).toBeInTheDocument()
  })

  it('applies default variant classes', () => {
    render(<Surface data-testid="surface">Content</Surface>)
    expect(screen.getByTestId('surface').className).toContain('bg-card')
  })

  it('applies muted variant', () => {
    render(
      <Surface variant="muted" data-testid="surface">
        Content
      </Surface>,
    )
    expect(screen.getByTestId('surface').className).toContain('bg-muted')
  })

  it('applies dark variant', () => {
    render(
      <Surface variant="dark" data-testid="surface">
        Content
      </Surface>,
    )
    expect(screen.getByTestId('surface').className).toContain('bg-secondary')
  })

  it('applies padding variants', () => {
    render(
      <Surface padding="sm" data-testid="surface">
        Content
      </Surface>,
    )
    expect(screen.getByTestId('surface').className).toContain('p-4')
  })

  it('applies padding=none', () => {
    render(
      <Surface padding="none" data-testid="surface">
        Content
      </Surface>,
    )
    const el = screen.getByTestId('surface')
    expect(el.className).not.toContain('p-4')
    expect(el.className).not.toContain('p-6')
  })

  it('merges custom className', () => {
    render(
      <Surface className="extra" data-testid="surface">
        Content
      </Surface>,
    )
    expect(screen.getByTestId('surface').className).toContain('extra')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Surface ref={ref}>Content</Surface>)
    expect(ref.current).not.toBeNull()
  })
})
