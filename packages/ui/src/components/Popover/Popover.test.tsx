import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Popover, PopoverContent, PopoverTrigger } from './Popover'

function PopoverFixture() {
  return (
    <Popover>
      <PopoverTrigger>Show popover</PopoverTrigger>
      <PopoverContent>Popover content here</PopoverContent>
    </Popover>
  )
}

describe('Popover', () => {
  it('does not show content initially', () => {
    render(<PopoverFixture />)
    expect(screen.queryByText('Popover content here')).not.toBeInTheDocument()
  })

  it('shows content after trigger click', async () => {
    const user = userEvent.setup()
    render(<PopoverFixture />)
    await user.click(screen.getByText('Show popover'))
    expect(screen.getByText('Popover content here')).toBeInTheDocument()
  })

  it('hides content after second trigger click (toggle)', async () => {
    const user = userEvent.setup()
    render(<PopoverFixture />)
    await user.click(screen.getByText('Show popover'))
    await user.click(screen.getByText('Show popover'))
    expect(screen.queryByText('Popover content here')).not.toBeInTheDocument()
  })

  it('closes on Escape key press', async () => {
    const user = userEvent.setup()
    render(<PopoverFixture />)
    await user.click(screen.getByText('Show popover'))
    await user.keyboard('{Escape}')
    expect(screen.queryByText('Popover content here')).not.toBeInTheDocument()
  })
})
