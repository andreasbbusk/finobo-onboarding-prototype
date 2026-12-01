import {
  Button,
  createResponsiveDialogHandle,
  DialogFooter,
  DialogHeader,
  Input,
  ResponsiveDialog,
  useOpenResponsiveDialog,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const meta: Meta = {
  title: 'Overlays / Responsive Dialog',
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
One content in two containers: the Dialog from \`sm\` up, and a full-width Drawer below it that swipes down to close. Each is the real component with its own motion.

- Open it with \`useOpenResponsiveDialog(handle)(payload)\`, not a trigger part, so one button serves both containers.
- The content is a function that gets \`Title\`, \`Description\` and \`close\` for the container that is open. Use them, so the dialog or sheet is named by its own title.
- An open one that crosses \`sm\` moves to the other container, and its content starts over.
- The sheet has no × button. Give the content its own cancel that calls \`close\`.
- Use Dialog instead when the content only ever shows on desktop, and Drawer for a side panel.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

function Example({ title = 'Remove Christmas Eve' }: { title?: string }) {
  // One handle per example: the docs page renders every story at once, and a handle drives one dialog.
  const [handle] = useState(() => createResponsiveDialogHandle())
  const open = useOpenResponsiveDialog(handle)
  return (
    <>
      <Button variant="outline" onClick={() => open(undefined)}>
        Remove closed day
      </Button>
      <ResponsiveDialog handle={handle} closeLabel="Close">
        {({ Title, Description, close }) => (
          <>
            <DialogHeader>
              <Title>{title}</Title>
              <Description>Thursday 24 December</Description>
            </DialogHeader>
            <Input aria-label="Note" placeholder="Resize the window across 640px" />
            <DialogFooter>
              <Button variant="outline" onClick={close}>
                Cancel
              </Button>
              <Button variant="destructive" onClick={close}>
                Remove
              </Button>
            </DialogFooter>
          </>
        )}
      </ResponsiveDialog>
    </>
  )
}

export const Default: Story = { render: () => <Example /> }

export const Phone: Story = {
  render: () => <Example />,
  globals: { viewport: { value: 'mobile1', isRotated: false } },
}

// A closed day's name is typed by an employee: a long unbroken one must wrap, not widen the sheet.
export const WorstCase: Story = {
  render: () => (
    <Example title="Remove Sankthansaftensekstraordinærelukningsdagforhelekundecentret og resten af ugen" />
  ),
  globals: { viewport: { value: 'mobile1', isRotated: false } },
}
