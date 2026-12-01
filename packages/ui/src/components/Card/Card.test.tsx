import { render, screen } from '@testing-library/react'
import { Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from './Card'

describe('Card', () => {
  it('renders children', () => {
    render(<Card>Card body</Card>)
    expect(screen.getByText('Card body')).toBeInTheDocument()
  })

  it('renders as a div', () => {
    render(<Card data-testid="card">Content</Card>)
    expect(screen.getByTestId('card').tagName).toBe('DIV')
  })

  it('merges custom className', () => {
    render(
      <Card className="my-card" data-testid="card">
        Content
      </Card>,
    )
    expect(screen.getByTestId('card').className).toContain('my-card')
  })

  it('forwards ref', () => {
    const ref = { current: null }
    render(<Card ref={ref}>Content</Card>)
    expect(ref.current).not.toBeNull()
  })
})

describe('CardHeader', () => {
  it('renders children', () => {
    render(<CardHeader>Header</CardHeader>)
    expect(screen.getByText('Header')).toBeInTheDocument()
  })
})

describe('CardTitle', () => {
  it('renders as h3', () => {
    render(<CardTitle>My Title</CardTitle>)
    expect(screen.getByText('My Title').tagName).toBe('H3')
  })
})

describe('CardDescription', () => {
  it('renders as p', () => {
    render(<CardDescription>A description</CardDescription>)
    expect(screen.getByText('A description').tagName).toBe('P')
  })
})

describe('CardContent', () => {
  it('renders children', () => {
    render(<CardContent>Content area</CardContent>)
    expect(screen.getByText('Content area')).toBeInTheDocument()
  })
})

describe('CardFooter', () => {
  it('renders children', () => {
    render(<CardFooter>Footer actions</CardFooter>)
    expect(screen.getByText('Footer actions')).toBeInTheDocument()
  })
})

describe('Card composition', () => {
  it('renders full card structure', () => {
    render(
      <Card>
        <CardHeader>
          <CardTitle>Account</CardTitle>
          <CardDescription>Manage your account settings.</CardDescription>
        </CardHeader>
        <CardContent>Content here</CardContent>
        <CardFooter>Save</CardFooter>
      </Card>,
    )
    expect(screen.getByText('Account')).toBeInTheDocument()
    expect(screen.getByText('Manage your account settings.')).toBeInTheDocument()
    expect(screen.getByText('Content here')).toBeInTheDocument()
    expect(screen.getByText('Save')).toBeInTheDocument()
  })
})
