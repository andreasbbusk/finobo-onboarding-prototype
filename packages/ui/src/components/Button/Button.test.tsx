import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MotionGlobalConfig } from 'motion/react'
import { Button, buttonVariants } from './Button'

describe('Button', () => {
  it('renders children', () => {
    render(<Button>Click me</Button>)
    expect(screen.getByRole('button', { name: 'Click me' })).toBeInTheDocument()
  })

  it('renders as a button element by default', () => {
    render(<Button>Save</Button>)
    expect(screen.getByRole('button').tagName).toBe('BUTTON')
  })

  it('applies default variant (primary)', () => {
    render(<Button>Primary</Button>)
    expect(screen.getByRole('button').className).toContain('bg-primary')
  })

  it('applies destructive variant', () => {
    render(<Button variant="destructive">Delete</Button>)
    expect(screen.getByRole('button').className).toContain('bg-destructive')
  })

  it('applies secondary variant', () => {
    render(<Button variant="secondary">Secondary</Button>)
    expect(screen.getByRole('button').className).toContain('bg-secondary')
  })

  it('applies outline variant', () => {
    render(<Button variant="outline">Outline</Button>)
    expect(screen.getByRole('button').className).toContain('border')
  })

  it('uses a pointer cursor', () => {
    render(<Button>Primary</Button>)
    expect(screen.getByRole('button').className).toContain('cursor-pointer')
  })

  it('applies link variant in ink with a static underline and touch height', () => {
    render(<Button variant="link">Link</Button>)
    const className = screen.getByRole('button').className.split(' ')
    expect(className).toEqual(
      expect.arrayContaining(['text-foreground', 'underline', 'min-h-touch', 'px-0', 'py-0']),
    )
    expect(className).not.toContain('px-6')
  })

  it('keeps a 44px-wide hit area under a short link label', () => {
    render(<Button variant="link">Ret</Button>)
    expect(screen.getByRole('button').className.split(' ')).toEqual(
      expect.arrayContaining(['relative', 'after:absolute', 'after:min-w-touch']),
    )
  })

  it('applies sm size', () => {
    render(<Button size="sm">Small</Button>)
    expect(screen.getByRole('button').className).toContain('min-h-9')
  })

  it('applies lg size', () => {
    render(<Button size="lg">Large</Button>)
    expect(screen.getByRole('button').className).toContain('min-h-12')
  })

  it('applies icon size', () => {
    render(
      <Button size="icon" aria-label="icon">
        +
      </Button>,
    )
    expect(screen.getByRole('button').className).toContain('h-touch')
  })

  it('merges custom className', () => {
    render(<Button className="extra-class">Button</Button>)
    expect(screen.getByRole('button').className).toContain('extra-class')
  })

  it('is disabled when disabled prop is passed', () => {
    render(<Button disabled>Disabled</Button>)
    expect(screen.getByRole('button')).toBeDisabled()
  })

  it('calls onClick handler when clicked', async () => {
    const user = userEvent.setup()
    const onClick = vi.fn()
    render(<Button onClick={onClick}>Click</Button>)
    await user.click(screen.getByRole('button'))
    expect(onClick).toHaveBeenCalledOnce()
  })

  it('does not fire onClick when disabled', async () => {
    const user = userEvent.setup()
    const onClick = vi.fn()
    render(
      <Button disabled onClick={onClick}>
        Disabled
      </Button>,
    )
    await user.click(screen.getByRole('button'))
    expect(onClick).not.toHaveBeenCalled()
  })

  it('drops the size padding from link classes used on an anchor', () => {
    const className = buttonVariants({ variant: 'link' }).split(' ')
    expect(className).toContain('px-0')
    expect(className).not.toContain('px-6')
  })

  it('renders a link when render is an anchor', () => {
    render(<Button render={<a href="/home" />}>Home</Button>)
    const link = screen.getByRole('link', { name: 'Home' })
    expect(link.tagName).toBe('A')
    expect(link.className).toContain('bg-primary')
  })

  it('forwards ref to DOM element', () => {
    const ref = { current: null }
    render(<Button ref={ref}>Ref</Button>)
    expect(ref.current).not.toBeNull()
  })

  it('is busy and disabled while pending, with the spinner only after 200 ms', () => {
    vi.useFakeTimers()
    render(
      <Button pending pendingLabel="Indlæser">
        Fortsæt
      </Button>,
    )
    const button = screen.getByRole('button', { name: 'Fortsæt' })

    expect(button).toBeDisabled()
    expect(button).toHaveAttribute('aria-busy', 'true')
    expect(button.querySelector('.animate-spin')).toBeNull()
    act(() => {
      vi.advanceTimersByTime(200)
    })
    expect(button.querySelector('.animate-spin')).not.toBeNull()
    expect(button).toHaveTextContent('Indlæser')
    expect(button).toHaveTextContent('Fortsæt')
    vi.useRealTimers()
  })

  it('keeps the spinner for 400 ms once shown, while the button is usable again at once', async () => {
    // Real timers: jsdom runs Motion's frames on them, and skipping animations ends an exit within a frame.
    MotionGlobalConfig.skipAnimations = true
    onTestFinished(() => {
      MotionGlobalConfig.skipAnimations = false
    })
    const spinner = () => screen.getByRole('button').querySelector('.animate-spin')
    const { rerender } = render(<Button pending>Fortsæt</Button>)
    await waitFor(() => expect(spinner()).not.toBeNull())
    rerender(<Button pending={false}>Fortsæt</Button>)

    const button = screen.getByRole('button', { name: 'Fortsæt' })
    expect(button).toBeEnabled()
    expect(button).not.toHaveAttribute('aria-busy')
    await act(() => new Promise((done) => setTimeout(done, 150)))
    expect(spinner()).not.toBeNull()
    await waitFor(() => expect(spinner()).toBeNull())
  })

  it('drops the spinner from the name when a slow call ends, while the ring animates away', async () => {
    const spinner = () => screen.getByRole('button').querySelector('.animate-spin')
    const { rerender } = render(<Button pending>Fortsæt</Button>)
    await waitFor(() => expect(spinner()).not.toBeNull())
    // Past the 400 ms hold, so the spinner leaves in the same render that ends pending.
    await act(() => new Promise((done) => setTimeout(done, 650)))
    rerender(<Button pending={false}>Fortsæt</Button>)

    expect(spinner()).not.toBeNull()
    expect(screen.getByRole('button', { name: 'Fortsæt' })).toBeEnabled()
  })
})
