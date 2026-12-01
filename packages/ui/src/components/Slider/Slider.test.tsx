import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Slider } from './Slider'

describe('Slider', () => {
  it('renders with slider role', () => {
    render(<Slider defaultValue={[50]} max={100} step={1} aria-label="Amount" />)
    expect(screen.getByRole('slider', { hidden: true })).toHaveAttribute('aria-label', 'Amount')
  })

  it('forwards aria-labelledby to the thumb', () => {
    render(
      <div>
        <span id="amount-label">Amount</span>
        <Slider defaultValue={[50]} max={100} step={1} aria-labelledby="amount-label" />
      </div>,
    )
    expect(screen.getByRole('slider', { hidden: true })).toHaveAttribute(
      'aria-labelledby',
      'amount-label',
    )
  })

  it('fires onValueChange when value updates', async () => {
    const user = userEvent.setup()
    const onValueChange = vi.fn()
    render(
      <Slider
        defaultValue={[25]}
        max={100}
        step={1}
        aria-label="Amount"
        onValueChange={onValueChange}
      />,
    )

    const slider = screen.getByRole('slider', { hidden: true })
    slider.focus()
    await user.keyboard('{ArrowRight}')

    expect(onValueChange).toHaveBeenCalled()
  })

  it('keeps a 44px touch target on the control', () => {
    render(<Slider defaultValue={[10]} max={100} step={1} aria-label="Amount" />)
    expect(screen.getByRole('slider', { hidden: true }).closest('.h-touch')).toBeInTheDocument()
  })

  it('merges custom className', () => {
    render(
      <Slider defaultValue={[10]} max={100} step={1} aria-label="Amount" className="my-slider" />,
    )
    expect(screen.getByRole('slider', { hidden: true }).closest('.my-slider')).toBeInTheDocument()
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Slider ref={ref} defaultValue={[10]} max={100} step={1} aria-label="Amount" />)
    expect(ref.current).not.toBeNull()
  })
})
