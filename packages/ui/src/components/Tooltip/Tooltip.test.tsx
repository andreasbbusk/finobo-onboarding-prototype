import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from './Tooltip'

function TooltipFixture() {
  return (
    <TooltipProvider>
      <Tooltip>
        <TooltipTrigger>Hover me</TooltipTrigger>
        <TooltipContent>Helpful tooltip</TooltipContent>
      </Tooltip>
    </TooltipProvider>
  )
}

describe('Tooltip', () => {
  it('renders the trigger', () => {
    render(<TooltipFixture />)
    expect(screen.getByText('Hover me')).toBeInTheDocument()
  })

  it('does not show tooltip content initially', () => {
    render(<TooltipFixture />)
    expect(screen.queryByText('Helpful tooltip')).not.toBeInTheDocument()
  })

  it('shows tooltip on focus', async () => {
    const user = userEvent.setup()
    render(<TooltipFixture />)
    await user.tab()
    expect(screen.getByRole('tooltip')).toBeInTheDocument()
  })

  it('hides tooltip after blur', async () => {
    const user = userEvent.setup()
    render(<TooltipFixture />)
    await user.tab()
    expect(screen.getByRole('tooltip')).toBeInTheDocument()
    await user.tab()
    expect(screen.queryByRole('tooltip')).not.toBeInTheDocument()
  })
})
