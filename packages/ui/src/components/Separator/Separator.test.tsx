import { render, screen } from '@testing-library/react'
import { Separator } from './Separator'

describe('Separator', () => {
  it('renders', () => {
    render(<Separator data-testid="sep" />)
    expect(screen.getByTestId('sep')).toBeInTheDocument()
  })

  it('defaults to horizontal orientation', () => {
    render(<Separator data-testid="sep" />)
    expect(screen.getByTestId('sep').className).toContain('h-px')
  })

  it('applies vertical orientation classes', () => {
    render(<Separator orientation="vertical" data-testid="sep" />)
    expect(screen.getByTestId('sep').className).toContain('w-px')
  })

  it('is always announced as a separator', () => {
    render(<Separator data-testid="sep" />)
    expect(screen.getByTestId('sep')).toHaveAttribute('role', 'separator')
  })

  it('merges custom className', () => {
    render(<Separator className="my-sep" data-testid="sep" />)
    expect(screen.getByTestId('sep').className).toContain('my-sep')
  })
})
