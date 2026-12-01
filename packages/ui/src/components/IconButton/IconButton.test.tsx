import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { IconButton } from './IconButton'

describe('IconButton', () => {
  it('renders with aria-label', () => {
    render(<IconButton aria-label="Close" />)
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument()
  })

  it('defaults to a transparent surface', () => {
    render(<IconButton aria-label="Menu" />)
    const className = screen.getByRole('button').className
    expect(className).toContain('bg-transparent')
    expect(className).toContain('cursor-pointer')
    expect(className).not.toMatch(/(^|\s)bg-primary(\s|$)/)
  })

  it('applies primary variant', () => {
    render(<IconButton aria-label="Add" variant="primary" />)
    expect(screen.getByRole('button').className).toContain('bg-primary')
  })

  it('renders destructive as an outline with a red glyph, not a red fill', () => {
    render(<IconButton aria-label="Delete" variant="destructive" />)
    const className = screen.getByRole('button').className
    expect(className).toContain('border-destructive')
    expect(className).toContain('text-destructive')
    expect(className).toContain('bg-transparent')
    // A solid red fill is the pattern this variant replaced.
    expect(className).not.toMatch(/(^|\s)bg-destructive(\s|$)/)
  })

  it('applies secondary variant', () => {
    render(<IconButton aria-label="Settings" variant="secondary" />)
    expect(screen.getByRole('button').className).toContain('bg-secondary')
  })

  it('applies outline variant', () => {
    render(<IconButton aria-label="Edit" variant="outline" />)
    expect(screen.getByRole('button').className).toContain('border')
  })

  it('applies sm size', () => {
    render(<IconButton aria-label="Small" size="sm" />)
    expect(screen.getByRole('button').className).toContain('h-8')
  })

  it('applies lg size', () => {
    render(<IconButton aria-label="Large" size="lg" />)
    expect(screen.getByRole('button').className).toContain('h-12')
  })

  it('is disabled when disabled prop is passed', () => {
    render(<IconButton aria-label="Disabled" disabled />)
    expect(screen.getByRole('button')).toBeDisabled()
  })

  it('calls onClick when clicked', async () => {
    const user = userEvent.setup()
    const onClick = vi.fn()
    render(<IconButton aria-label="Click" onClick={onClick} />)
    await user.click(screen.getByRole('button'))
    expect(onClick).toHaveBeenCalledOnce()
  })

  it('renders a link when render is an anchor', () => {
    render(
      <IconButton aria-label="Link" render={<a href="/settings" />}>
        Settings
      </IconButton>,
    )
    expect(screen.getByRole('link').tagName).toBe('A')
  })

  it('merges custom className', () => {
    render(<IconButton aria-label="Custom" className="extra" />)
    expect(screen.getByRole('button').className).toContain('extra')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<IconButton aria-label="Ref" ref={ref} />)
    expect(ref.current).not.toBeNull()
  })
})
