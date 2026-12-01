import { render, screen } from '@testing-library/react'
import {
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableFooter,
  TableHead,
  TableHeader,
  TableRow,
} from './Table'

describe('Table', () => {
  it('renders a table element', () => {
    render(
      <Table>
        <TableBody>
          <TableRow>
            <TableCell>Cell</TableCell>
          </TableRow>
        </TableBody>
      </Table>,
    )
    expect(screen.getByRole('table')).toBeInTheDocument()
  })

  it('merges custom className', () => {
    render(
      <Table className="my-table">
        <TableBody>
          <TableRow>
            <TableCell>C</TableCell>
          </TableRow>
        </TableBody>
      </Table>,
    )
    expect(screen.getByRole('table').className).toContain('my-table')
  })
})

describe('TableHeader', () => {
  it('renders thead', () => {
    render(
      <table>
        <TableHeader data-testid="thead">
          <TableRow>
            <TableHead>Name</TableHead>
          </TableRow>
        </TableHeader>
      </table>,
    )
    expect(screen.getByTestId('thead').tagName).toBe('THEAD')
  })
})

describe('TableBody', () => {
  it('renders tbody', () => {
    render(
      <table>
        <TableBody data-testid="tbody">
          <TableRow>
            <TableCell>Row</TableCell>
          </TableRow>
        </TableBody>
      </table>,
    )
    expect(screen.getByTestId('tbody').tagName).toBe('TBODY')
  })
})

describe('TableRow and TableCell', () => {
  it('renders row with cells', () => {
    render(
      <table>
        <TableBody>
          <TableRow>
            <TableCell>Alice</TableCell>
            <TableCell>Engineer</TableCell>
          </TableRow>
        </TableBody>
      </table>,
    )
    expect(screen.getByText('Alice')).toBeInTheDocument()
    expect(screen.getByText('Engineer')).toBeInTheDocument()
  })
})

describe('TableCaption', () => {
  it('renders caption text', () => {
    render(
      <Table>
        <TableCaption>User list</TableCaption>
        <TableBody>
          <TableRow>
            <TableCell>Row</TableCell>
          </TableRow>
        </TableBody>
      </Table>,
    )
    expect(screen.getByText('User list')).toBeInTheDocument()
  })
})

describe('Full table composition', () => {
  it('renders a complete table', () => {
    render(
      <Table>
        <TableHeader>
          <TableRow>
            <TableHead>Name</TableHead>
            <TableHead>Role</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          <TableRow>
            <TableCell>Alice</TableCell>
            <TableCell>Admin</TableCell>
          </TableRow>
        </TableBody>
        <TableFooter>
          <TableRow>
            <TableCell>Total: 1</TableCell>
          </TableRow>
        </TableFooter>
      </Table>,
    )
    expect(screen.getByText('Name')).toBeInTheDocument()
    expect(screen.getByText('Alice')).toBeInTheDocument()
    expect(screen.getByText('Total: 1')).toBeInTheDocument()
  })
})
