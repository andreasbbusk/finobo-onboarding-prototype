import { render } from '@testing-library/react'
import { Icon } from './Icon'

describe('Icon', () => {
  it('renders an svg with its path children', () => {
    const { container } = render(
      <Icon>
        <path d="M5 12h14" />
      </Icon>,
    )
    const svg = container.querySelector('svg')
    expect(svg).toBeInTheDocument()
    expect(svg?.querySelector('path')).toBeInTheDocument()
  })

  it('is decorative (aria-hidden) by default', () => {
    const { container } = render(
      <Icon>
        <path d="M5 12h14" />
      </Icon>,
    )
    const svg = container.querySelector('svg')
    expect(svg).toHaveAttribute('aria-hidden', 'true')
    expect(svg).not.toHaveAttribute('role')
  })

  it('exposes an accessible label when a title is provided', () => {
    const { container, getByText } = render(
      <Icon title="Search">
        <path d="M5 12h14" />
      </Icon>,
    )
    const svg = container.querySelector('svg')
    expect(svg).toHaveAttribute('role', 'img')
    expect(svg).toHaveAttribute('aria-label', 'Search')
    expect(svg).not.toHaveAttribute('aria-hidden')
    expect(getByText('Search').tagName.toLowerCase()).toBe('title')
  })

  it('applies the size prop to width and height', () => {
    const { container } = render(
      <Icon size={32}>
        <path d="M5 12h14" />
      </Icon>,
    )
    const svg = container.querySelector('svg')
    expect(svg).toHaveAttribute('width', '32')
    expect(svg).toHaveAttribute('height', '32')
  })

  it('merges a custom className', () => {
    const { container } = render(
      <Icon className="size-4 text-primary">
        <path d="M5 12h14" />
      </Icon>,
    )
    expect(container.querySelector('svg')?.getAttribute('class')).toContain('text-primary')
  })
})
