// The probe settings both app modules share.

@export()
@description('Failed liveness probes in a row after which Container Apps restarts the container.')
var livenessProbeFailureThreshold = 3

@export()
@description('Seconds the readiness and liveness probes wait for an answer. The default of 1 timed out on healthy containers often enough to restart one, and with one replica a slow answer beats leaving rotation with nothing left to serve.')
var probeTimeoutSeconds = 5
