import { render, screen } from '@testing-library/react'
import { Container } from './Container'

describe('Container', () => {
  it('renders children', () => {
    render(<Container>Page content</Container>)
    expect(screen.getByText('Page content')).toBeInTheDocument()
  })

  it('renders as a div', () => {
    render(<Container data-testid="container">Content</Container>)
    expect(screen.getByTestId('container').tagName).toBe('DIV')
  })

  it('applies max-width and centering classes', () => {
    render(<Container data-testid="container">Content</Container>)
    const el = screen.getByTestId('container')
    expect(el.className).toContain('mx-auto')
    expect(el.className).toContain('max-w-7xl')
  })

  it('merges custom className', () => {
    render(
      <Container className="extra-class" data-testid="container">
        Content
      </Container>,
    )
    expect(screen.getByTestId('container').className).toContain('extra-class')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Container ref={ref}>Content</Container>)
    expect(ref.current).not.toBeNull()
  })
})
