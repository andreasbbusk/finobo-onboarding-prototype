import { render, screen } from '@testing-library/react'
import {
  DescriptionDetail,
  DescriptionItem,
  DescriptionList,
  DescriptionTerm,
} from './DescriptionList'

describe('DescriptionList', () => {
  it('renders as dl', () => {
    render(<DescriptionList data-testid="dl" />)
    expect(screen.getByTestId('dl').tagName).toBe('DL')
  })

  it('merges custom className', () => {
    render(<DescriptionList className="my-dl" data-testid="dl" />)
    expect(screen.getByTestId('dl').className).toContain('my-dl')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<DescriptionList ref={ref} />)
    expect(ref.current).not.toBeNull()
  })
})

describe('DescriptionTerm', () => {
  it('renders as dt', () => {
    render(<DescriptionTerm>Name</DescriptionTerm>)
    expect(screen.getByText('Name').tagName).toBe('DT')
  })
})

describe('DescriptionDetail', () => {
  it('renders as dd', () => {
    render(<DescriptionDetail>John Doe</DescriptionDetail>)
    expect(screen.getByText('John Doe').tagName).toBe('DD')
  })
})

describe('DescriptionList composition', () => {
  it('renders full structure', () => {
    render(
      <DescriptionList>
        <DescriptionItem>
          <DescriptionTerm>Name</DescriptionTerm>
          <DescriptionDetail>John Doe</DescriptionDetail>
        </DescriptionItem>
      </DescriptionList>,
    )
    expect(screen.getByText('Name')).toBeInTheDocument()
    expect(screen.getByText('John Doe')).toBeInTheDocument()
  })
})
