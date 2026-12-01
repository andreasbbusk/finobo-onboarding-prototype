// The severity, windows and threshold of the alerts main.bicep deploys. One set for every environment;
// a change goes out with main.bicep, which a release deploys when bicep/ has changed.

import { AlertTuning } from './alert-types.bicep'

type InfrastructureAlertTuning = {
  deadLetters: AlertTuning
  hubSpotNotDraining: AlertTuning
  invitationNotDraining: AlertTuning
  replicaFailures: AlertTuning
  postgresDown: AlertTuning
  postgresStorage: AlertTuning
  postgresCpu: AlertTuning
  postgresCpuCredits: AlertTuning
}

// Severity 1 throughout, so no alert in the Teams channel reads as less urgent than another.
@export()
var infrastructureAlertTuning InfrastructureAlertTuning = {
  deadLetters: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT5M'
    threshold: 0
  }
  // A write's own retries keep it on the queue for about 31 minutes, so the window must stay longer than that.
  hubSpotNotDraining: {
    severity: 1
    evaluationFrequency: 'PT15M'
    windowSize: 'PT1H'
    threshold: 0
  }
  // A retried invitation stays queued for about 31 minutes, far longer than a burst takes to drain, so the window must outlast it.
  invitationNotDraining: {
    severity: 1
    evaluationFrequency: 'PT15M'
    windowSize: 'PT1H'
    threshold: 0
  }
  // System log rows arrive up to about 20 minutes late, so an hour still holds two restarts about 40 minutes apart.
  replicaFailures: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT1H'
    // A count, not seconds: fires above it, so on 2+ restarts per app in the window; one that heals itself needs no action.
    threshold: 1
  }
  // Longer than a missed sample or a quick restart, short enough that an outage fires within minutes.
  postgresDown: {
    severity: 1
    evaluationFrequency: 'PT1M'
    windowSize: 'PT5M'
    threshold: 1
  }
  // A percentage; autoGrow is off, so the disk grows only when storageSizeGB is raised.
  postgresStorage: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    threshold: 80
  }
  postgresCpu: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    threshold: 80
  }
  // A credit is one vCPU-minute at full speed.
  postgresCpuCredits: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    threshold: 30
  }
}
