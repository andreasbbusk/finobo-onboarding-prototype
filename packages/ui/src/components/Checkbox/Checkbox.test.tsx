import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Checkbox } from './Checkbox'

describe('Checkbox', () => {
  it('renders with role=checkbox', () => {
    render(<Checkbox />)
    expect(screen.getByRole('checkbox')).toBeInTheDocument()
  })

  it('keeps a 44px hit area around the 20px box', () => {
    render(<Checkbox />)
    expect(screen.getByRole('checkbox').className.split(' ')).toEqual(
      expect.arrayContaining(['relative', 'after:absolute', 'after:size-touch']),
    )
  })

  it('is unchecked by default', () => {
    render(<Checkbox />)
    expect(screen.getByRole('checkbox')).not.toBeChecked()
  })

  it('renders as checked when defaultChecked is true', () => {
    render(<Checkbox defaultChecked />)
    expect(screen.getByRole('checkbox')).toBeChecked()
  })

  it('toggles checked state on click', async () => {
    const user = userEvent.setup()
    render(<Checkbox />)
    const cb = screen.getByRole('checkbox')
    expect(cb).not.toBeChecked()
    await user.click(cb)
    expect(cb).toBeChecked()
    await user.click(cb)
    expect(cb).not.toBeChecked()
  })

  it('fires onCheckedChange when toggled', async () => {
    const user = userEvent.setup()
    const onCheckedChange = vi.fn()
    render(<Checkbox onCheckedChange={onCheckedChange} />)
    await user.click(screen.getByRole('checkbox'))
    expect(onCheckedChange.mock.calls[0]?.[0]).toBe(true)
  })

  it('is disabled when disabled prop is set', () => {
    render(<Checkbox disabled />)
    expect(screen.getByRole('checkbox')).toHaveAttribute('aria-disabled', 'true')
  })

  it('merges custom className', () => {
    render(<Checkbox className="my-check" />)
    expect(screen.getByRole('checkbox').className).toContain('my-check')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Checkbox ref={ref} />)
    expect(ref.current).not.toBeNull()
  })
})
