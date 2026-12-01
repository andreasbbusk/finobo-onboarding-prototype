import { render, screen } from '@testing-library/react'
import { Stat } from './Stat'

describe('Stat', () => {
  it('renders label and value', () => {
    render(<Stat label="Revenue" value="€12,000" />)
    expect(screen.getByText('Revenue')).toBeInTheDocument()
    expect(screen.getByText('€12,000')).toBeInTheDocument()
  })

  it('renders trend label when provided', () => {
    render(<Stat label="Revenue" value="€12k" trend={{ label: '+12%', positive: true }} />)
    expect(screen.getByText('+12%')).toBeInTheDocument()
  })

  it('uses destructive for a negative trend', () => {
    render(<Stat label="Balance" value="Kr 18,200" trend={{ label: '-3%', positive: false }} />)
    expect(screen.getByText('-3%').className).toContain('text-destructive')
  })

  it('does not render trend when omitted', () => {
    render(<Stat label="Revenue" value="€12k" />)
    expect(screen.queryByText(/%/)).not.toBeInTheDocument()
  })

  it('renders description when provided', () => {
    render(<Stat label="Revenue" value="€12k" description="vs last month" />)
    expect(screen.getByText('vs last month')).toBeInTheDocument()
  })

  it('merges custom className', () => {
    render(<Stat label="L" value="V" className="my-stat" data-testid="stat" />)
    expect(screen.getByTestId('stat').className).toContain('my-stat')
  })
})
