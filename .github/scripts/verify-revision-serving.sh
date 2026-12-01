#!/usr/bin/env bash
# The revision wait of deploy-app.yml (api and web) and deploy-entra-mail-router.yml.
# Reads APP, RESOURCE_GROUP and DIGEST; FAILURE_HINT, if set, ends every error with the app's likeliest cause.
set -euo pipefail

hint="${FAILURE_HINT:+ $FAILURE_HINT}"

for attempt in $(seq 1 30); do
  app=$(az containerapp show --name "$APP" --resource-group "$RESOURCE_GROUP" --output json)
  revision=$(echo "$app" | jq -r '.properties.latestRevisionName')
  ready=$(echo "$app" | jq -r '.properties.latestReadyRevisionName')
  state=$(az containerapp revision show --name "$APP" --resource-group "$RESOURCE_GROUP" \
    --revision "$revision" --output json)
  image=$(echo "$state" | jq -r '.properties.template.containers[0].image')
  weight=$(echo "$state" | jq -r '.properties.trafficWeight')
  running=$(echo "$state" | jq -r '.properties.runningState')
  health=$(echo "$state" | jq -r '.properties.healthState')
  provisioning=$(echo "$state" | jq -r '.properties.provisioningState')
  provisioning_error=$(echo "$state" | jq -r '.properties.provisioningError // empty')
  echo "attempt $attempt: $revision runs $image — $provisioning, $running/$health, ${weight}% of traffic, latest ready is $ready"
  case "$image" in
    *"@$DIGEST")
      if [ "$provisioning" = "Failed" ]; then
        echo "::error::$revision failed to provision (${provisioning_error:-Azure gave no provisioningError}), so it will not take over traffic and the previous revision is still serving. Its system log stream has the details.$hint"
        exit 1
      fi
      # runningState is an open list (RunningAtMaxScale, azure-sdk-for-net#48044), and Azure does not say
      # what a scaled-to-zero revision reports, so only these values stop the wait.
      case "$running" in
        ActivationFailed | Failed | Degraded | Stopped | Deactivated)
          echo "::error::$revision is $running/$health, so it will not take over traffic and the previous revision is still serving. Check the container app's log stream — the image, its configuration or a probe is the cause.$hint"
          exit 1
          ;;
        Processing | Activating | Scaling | Deprovisioning) ;;
        *)
          # Not "Running": the API and the web app scale to zero in dev. Microsoft documents Provisioned
          # as reached before a revision scales to zero, so an idle release still passes.
          if [ "$provisioning" = "Provisioned" ] && [ "$weight" = "100" ]; then
            echo "$revision is serving, on $DIGEST (runningState $running, healthState $health)"
            exit 0
          fi
          ;;
      esac
      ;;
  esac
  sleep 10
done
echo "::error::$APP never moved traffic onto a revision running $DIGEST — the newest revision is $revision, running $image. Either it never became ready and the previous revision is still serving, or something else deployed this app after this job did. Check the container app's revision list and its log stream.$hint"
exit 1
