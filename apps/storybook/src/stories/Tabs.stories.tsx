import { Card, Tabs, TabsContent, TabsList, TabsTrigger } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Overlays / Tabs',
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <Tabs defaultValue="overview" className="w-full max-w-lg">
      <TabsList>
        <TabsTrigger value="overview">Overview</TabsTrigger>
        <TabsTrigger value="details">Details</TabsTrigger>
        <TabsTrigger value="history">History</TabsTrigger>
      </TabsList>
      <TabsContent value="overview">
        <Card className="p-6">
          <p className="text-sm text-foreground">Overview content goes here.</p>
        </Card>
      </TabsContent>
      <TabsContent value="details">
        <Card className="p-6">
          <p className="text-sm text-foreground">Details content goes here.</p>
        </Card>
      </TabsContent>
      <TabsContent value="history">
        <Card className="p-6">
          <p className="text-sm text-foreground">History content goes here.</p>
        </Card>
      </TabsContent>
    </Tabs>
  ),
}

export const Underline: Story = {
  render: () => (
    <Tabs defaultValue="ada" className="w-full max-w-lg">
      <TabsList variant="underline">
        <TabsTrigger value="ada">Ada</TabsTrigger>
        <TabsTrigger value="grace">Grace</TabsTrigger>
        <TabsTrigger value="alan">Alan</TabsTrigger>
      </TabsList>
      <TabsContent value="ada">Ada's form.</TabsContent>
      <TabsContent value="grace">Grace's form.</TabsContent>
      <TabsContent value="alan">Alan's form.</TabsContent>
    </Tabs>
  ),
}
