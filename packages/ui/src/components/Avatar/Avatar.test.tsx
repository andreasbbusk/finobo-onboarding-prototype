import { render, screen } from '@testing-library/react'
import { Avatar, AvatarFallback } from './Avatar'

describe('Avatar', () => {
  it('shows the fallback when there is no image', () => {
    render(
      <Avatar>
        <AvatarFallback>A</AvatarFallback>
      </Avatar>,
    )
    expect(screen.getByText('A')).toBeInTheDocument()
  })

  it('defaults to the small size', () => {
    render(
      <Avatar data-testid="avatar">
        <AvatarFallback>A</AvatarFallback>
      </Avatar>,
    )
    expect(screen.getByTestId('avatar').className).toContain('size-8')
    expect(screen.getByText('A').className).toContain('bg-primary')
  })

  it('applies the medium size', () => {
    render(
      <Avatar size="md" data-testid="avatar">
        <AvatarFallback>A</AvatarFallback>
      </Avatar>,
    )
    expect(screen.getByTestId('avatar').className).toContain('size-10')
  })

  it('merges a custom className on the root', () => {
    render(
      <Avatar className="custom-class" data-testid="avatar">
        <AvatarFallback>A</AvatarFallback>
      </Avatar>,
    )
    expect(screen.getByTestId('avatar').className).toContain('custom-class')
  })
})
