import {
  Badge,
  Table,
  TableBody,
  TableCaption,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Data Display / Table',
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Table primitives following Finobo brand rules.

**Brand rules:**
- Header row: dark blue background, white text.
- Data rows: white background, dark blue text.
- 1px light grey separator between rows.
- Entire table wrapped in a rounded container.
        `,
      },
    },
    productSurface: 'room',
  },
}

export default meta
type Story = StoryObj

const mockData = [
  { name: 'Mortgage', bank: '6.2%', finobo: '4.1%', saving: 'Kr 3,800/mo', status: 'Active' },
  { name: 'Car loan', bank: '8.5%', finobo: '5.9%', saving: 'Kr 1,200/mo', status: 'Active' },
  { name: 'Student loan', bank: '4.0%', finobo: '2.8%', saving: 'Kr 420/mo', status: 'Pending' },
]

export const Default: Story = {
  render: () => (
    <Table>
      <TableCaption>Your loans compared to typical bank rates.</TableCaption>
      <TableHeader>
        <TableRow>
          <TableHead>Loan type</TableHead>
          <TableHead>Bank rate</TableHead>
          <TableHead>Finobo rate</TableHead>
          <TableHead>Monthly saving</TableHead>
          <TableHead>Status</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {mockData.map((row) => (
          <TableRow key={row.name}>
            <TableCell className="font-medium">{row.name}</TableCell>
            <TableCell className="text-destructive">{row.bank}</TableCell>
            <TableCell className="text-primary">{row.finobo}</TableCell>
            <TableCell className="font-semibold">{row.saving}</TableCell>
            <TableCell>
              <Badge variant={row.status === 'Active' ? 'success' : 'muted'}>{row.status}</Badge>
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  ),
}
