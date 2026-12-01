import { EnvironmentName } from './naming.bicep'

// The Teams channels the alerts email.

type EmailAddressByEnvironment = {
  dev: string
  staging: string
  prod: string
}

var teamsAlertChannelEmailAddress = 'ef7921c1.finobo.dk@emea.teams.ms'

var teamsAlertTestChannelEmailAddress = '25c0c0e0.finobo.dk@emea.teams.ms'

// Staging alerts all the time, into a muted channel.
@export()
@description('The Teams alert channel each environment\'s alerts email. Blank adds no email receiver.')
var alertChannelEmailAddresses EmailAddressByEnvironment = {
  dev: ''
  staging: teamsAlertTestChannelEmailAddress
  prod: teamsAlertChannelEmailAddress
}

// A blank entry switches the environment's alerts off; a deployment never deletes an alert it no longer declares.
@export()
func alertsEnabled(environmentName EnvironmentName) bool => !empty(alertChannelEmailAddresses[environmentName])
