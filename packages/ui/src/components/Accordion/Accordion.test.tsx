import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Accordion, AccordionContent, AccordionItem, AccordionTrigger } from './Accordion'

function AccordionFixture() {
  return (
    <Accordion>
      <AccordionItem value="item-1">
        <AccordionTrigger>What is Finobo?</AccordionTrigger>
        <AccordionContent>Finobo is a financial platform.</AccordionContent>
      </AccordionItem>
      <AccordionItem value="item-2">
        <AccordionTrigger>How does billing work?</AccordionTrigger>
        <AccordionContent>Billing is monthly.</AccordionContent>
      </AccordionItem>
    </Accordion>
  )
}

describe('Accordion', () => {
  it('renders all triggers', () => {
    render(<AccordionFixture />)
    expect(screen.getByText('What is Finobo?')).toBeInTheDocument()
    expect(screen.getByText('How does billing work?')).toBeInTheDocument()
  })

  it('content is not in the DOM by default (collapsed)', () => {
    render(<AccordionFixture />)
    expect(screen.queryByText('Finobo is a financial platform.')).not.toBeInTheDocument()
  })

  it('expands content when trigger is clicked', async () => {
    const user = userEvent.setup()
    render(<AccordionFixture />)
    await user.click(screen.getByText('What is Finobo?'))
    expect(screen.getByText('Finobo is a financial platform.')).toBeVisible()
  })

  it('trigger has aria-expanded=false when collapsed', () => {
    render(<AccordionFixture />)
    const trigger = screen.getByRole('button', { name: 'What is Finobo?' })
    expect(trigger).toHaveAttribute('aria-expanded', 'false')
  })

  it('trigger has aria-expanded=true when expanded', async () => {
    const user = userEvent.setup()
    render(<AccordionFixture />)
    await user.click(screen.getByRole('button', { name: 'What is Finobo?' }))
    expect(screen.getByRole('button', { name: 'What is Finobo?' })).toHaveAttribute(
      'aria-expanded',
      'true',
    )
  })

  it('collapses when trigger is clicked again (collapsible)', async () => {
    const user = userEvent.setup()
    render(<AccordionFixture />)
    const trigger = screen.getByRole('button', { name: 'What is Finobo?' })
    await user.click(trigger)
    await user.click(trigger)
    expect(trigger).toHaveAttribute('aria-expanded', 'false')
  })

  it('only one item open at a time with type=single', async () => {
    const user = userEvent.setup()
    render(<AccordionFixture />)
    await user.click(screen.getByRole('button', { name: 'What is Finobo?' }))
    await user.click(screen.getByRole('button', { name: 'How does billing work?' }))
    expect(screen.getByRole('button', { name: 'How does billing work?' })).toHaveAttribute(
      'aria-expanded',
      'true',
    )
    expect(screen.getByRole('button', { name: 'What is Finobo?' })).toHaveAttribute(
      'aria-expanded',
      'false',
    )
  })
})
