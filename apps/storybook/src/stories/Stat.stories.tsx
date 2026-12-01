import { Card, Stat } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Data Display / Stat',
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <Stat
      label="Total savings"
      value="Kr 42,800"
      trend={{ label: '+12% vs last year', positive: true }}
    />
  ),
}

export const Negative: Story = {
  render: () => (
    <Stat
      label="Outstanding balance"
      value="Kr 18,200"
      trend={{ label: '-3% this month', positive: false }}
    />
  ),
}

export const Neutral: Story = {
  render: () => <Stat label="Rate" value="4.1%" description="Fixed for 3 years" />,
}

export const InCards: Story = {
  parameters: { productSurface: 'room' },
  render: () => (
    <div className="grid grid-cols-3 gap-4">
      <Card className="p-6">
        <Stat
          label="Monthly saving"
          value="Kr 2,340"
          trend={{ label: '+8% vs last month', positive: true }}
        />
      </Card>
      <Card className="p-6">
        <Stat
          label="Annual saving"
          value="Kr 28,080"
          trend={{ label: 'vs bank rates', positive: true }}
        />
      </Card>
      <Card className="p-6">
        <Stat label="Rate" value="4.1%" description="Fixed for 3 years" />
      </Card>
    </div>
  ),
}
