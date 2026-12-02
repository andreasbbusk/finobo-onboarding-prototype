import { render, screen } from '@testing-library/react'
import { StepProgress } from './StepProgress'

function segmentStates(bar: HTMLElement) {
  return [...bar.querySelectorAll('[data-state]')].map((segment) =>
    segment.getAttribute('data-state'),
  )
}

describe('StepProgress', () => {
  it('announces the label once, through the progressbar value', () => {
    render(<StepProgress aria-label="Trin" current={3} total={7} label="3 af 7" />)

    const bar = screen.getByRole('progressbar', { name: 'Trin' })
    expect(bar).toHaveAttribute('aria-valuenow', '3')
    expect(bar).toHaveAttribute('aria-valuemin', '1')
    expect(bar).toHaveAttribute('aria-valuemax', '7')
    expect(bar).toHaveAttribute('aria-valuetext', '3 af 7')
    expect(screen.getByText('3 af 7')).toHaveAttribute('aria-hidden', 'true')
  })

  it('marks steps before current as done and steps after it as upcoming', () => {
    render(<StepProgress aria-label="Trin" current={3} total={7} label="3 af 7" />)

    expect(segmentStates(screen.getByRole('progressbar'))).toEqual([
      'done',
      'done',
      'current',
      'upcoming',
      'upcoming',
      'upcoming',
      'upcoming',
    ])
  })

  it('marks every step done and keeps the value in range past the last step', () => {
    render(<StepProgress aria-label="Trin" current={8} total={7} label="Alle trin gennemført" />)

    const bar = screen.getByRole('progressbar')
    expect(bar).toHaveAttribute('aria-valuenow', '7')
    expect(bar).toHaveAttribute('aria-valuetext', 'Alle trin gennemført')
    expect(segmentStates(bar)).toEqual(Array(7).fill('done'))
  })

  it('renders nothing when there are no steps', () => {
    const { container } = render(
      <StepProgress aria-label="Trin" current={1} total={0} label="0 af 0" />,
    )
    expect(container).toBeEmptyDOMElement()
  })

  it('shows the title above the bar when given one', () => {
    render(<StepProgress aria-label="Trin" current={3} total={7} label="3 af 7" title="Gæld" />)

    expect(screen.getByText('Gæld')).toHaveAttribute('aria-hidden', 'true')
    expect(screen.getByRole('progressbar')).toHaveAttribute('aria-valuetext', '3 af 7')
  })
})
