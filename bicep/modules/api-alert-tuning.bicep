// The severity, windows and threshold of the alerts api.bicep deploys. One set for every environment;
// a change goes out with the API's next release.

import { AlertTuning } from './alert-types.bicep'

type ApiAlertTuning = {
  apiCpu: AlertTuning
  apiMemory: AlertTuning
}

@export()
var apiAlertTuning ApiAlertTuning = {
  // A percentage of the container's limit, so it holds whatever size the API is given.
  apiCpu: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    threshold: 80
  }
  apiMemory: {
    severity: 1
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    threshold: 80
  }
}
