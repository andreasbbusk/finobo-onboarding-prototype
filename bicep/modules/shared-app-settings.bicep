// Non-secret settings both .NET container apps read. Imported by api.bicep and entra-mail-router.bicep
// so the two cannot report to different Sentry projects or mail from different senders. No resources.

import { EnvironmentName } from './naming.bicep'

// One required property per EmailKind member in FinoboPlatform.Core. Sealed because the apps silently
// ignore an address for a kind the code does not have.
@sealed()
type MailSenders = {
  account: string
}

type MailSendersByEnvironment = {
  dev: MailSenders
  staging: MailSenders
  prod: MailSenders
}

@description('Resend verifies the domain, not the mailbox, so each address needs a real mailbox for replies. Prod mail fails until finobo.dk is verified in Resend.')
var mailSenders MailSendersByEnvironment = {
  dev: {
    account: 'Finobo <account@beta.finobo.dk>'
  }
  staging: {
    account: 'Finobo <account@beta.finobo.dk>'
  }
  prod: {
    account: 'Finobo <account@finobo.dk>'
  }
}

// Derived from the map, so a new kind needs no change in the templates that spread this.
@export()
@description('Resend__Senders__{Kind} for every kind of mail, the kind capitalised to its EmailKind member name.')
func mailSenderSettings(environmentName EnvironmentName) object =>
  toObject(
    items(mailSenders[environmentName]),
    sender => 'Resend__Senders__${toUpper(take(sender.key, 1))}${skip(sender.key, 1)}',
    sender => sender.value
  )

@export()
@description('The one Sentry project every environment and both apps report to.')
var sentryDsn = 'https://98b9c802aa708229c038825131832ea1@o4511534334607360.ingest.de.sentry.io/4511574073737296'
