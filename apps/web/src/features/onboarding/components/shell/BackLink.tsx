import { Button } from '@finobo/ui'
import { ArrowLeft } from 'lucide-react'

import * as m from '~/paraglide/messages.js'

/** The desktop back: a text link with an arrow. Below lg the outline button is back. */
export function BackLink({ onClick, className }: { onClick: () => void; className?: string }) {
  return (
    <Button type="button" variant="link" className={className} onClick={onClick}>
      <ArrowLeft size={16} strokeWidth={2} aria-hidden />
      {m.onboarding_back()}
    </Button>
  )
}
