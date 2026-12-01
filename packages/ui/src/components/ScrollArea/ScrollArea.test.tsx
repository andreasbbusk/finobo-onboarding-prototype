import { render, screen } from '@testing-library/react'
import { ScrollArea } from './ScrollArea'

describe('ScrollArea', () => {
  it('renders children', () => {
    render(
      <ScrollArea>
        <p>Morning</p>
      </ScrollArea>,
    )
    expect(screen.getByText('Morning')).toBeInTheDocument()
  })

  it('puts className on the viewport', () => {
    const { container } = render(<ScrollArea className="max-h-72">Times</ScrollArea>)
    const viewport = container.querySelector('[data-slot="scroll-area-viewport"]')
    const root = container.querySelector('[data-slot="scroll-area"]')

    expect(viewport).toHaveClass('max-h-72')
    expect(root).not.toHaveClass('max-h-72')
  })

  it('contains overscroll only for a fine pointer while the list overflows', () => {
    const { container } = render(<ScrollArea>Times</ScrollArea>)
    const viewport = container.querySelector('[data-slot="scroll-area-viewport"]')

    expect(viewport).toHaveClass('pointer-fine:data-has-overflow-y:overscroll-contain')
    expect(viewport).not.toHaveClass('data-has-overflow-y:overscroll-contain')
    expect(viewport).not.toHaveClass('overscroll-contain')
  })

  it('puts aria-labelledby on the viewport only', () => {
    const { container } = render(<ScrollArea aria-labelledby="times-heading">Times</ScrollArea>)
    const viewport = container.querySelector('[data-slot="scroll-area-viewport"]')
    const root = container.querySelector('[data-slot="scroll-area"]')

    expect(viewport).toHaveAttribute('aria-labelledby', 'times-heading')
    expect(viewport).toHaveAttribute('role', 'region')
    expect(root).not.toHaveAttribute('aria-labelledby')
  })

  it('stays presentational without a label', () => {
    const { container } = render(<ScrollArea>Times</ScrollArea>)
    const viewport = container.querySelector('[data-slot="scroll-area-viewport"]')

    expect(viewport).toHaveAttribute('role', 'presentation')
  })
})
