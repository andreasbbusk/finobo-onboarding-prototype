import { Card, CardContent, CardDescription, CardHeader, CardTitle, Separator } from '@finobo/ui'
import { EmailForm } from './EmailForm'
import { PasswordForm } from './PasswordForm'
import { PhoneForm } from './PhoneForm'

interface AccountCardProps {
  currentEmail: string | null
  currentPhone: string | null
}

export function AccountCard({ currentEmail, currentPhone }: AccountCardProps) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Login & security</CardTitle>
        <CardDescription>
          Update your email address or mobile number, or change your password.
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-6">
        <EmailForm currentEmail={currentEmail} />
        <Separator />
        <PhoneForm currentPhone={currentPhone} />
        <Separator />
        <PasswordForm />
      </CardContent>
    </Card>
  )
}
