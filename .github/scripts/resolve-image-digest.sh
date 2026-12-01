#!/usr/bin/env bash
# The tag-to-digest step of deploy-app.yml (api and web), deploy-entra-mail-router.yml, deploy-migrations.yml and rollback.yml.
# Reads REGISTRY, IMAGE_NAME and IMAGE_TAG, and writes digest to GITHUB_OUTPUT. EXPECTED_DIGEST, if set, is the
# digest the tag must still name; FAILURE_HINT, if set, ends every error with what publishes the image.
set -euo pipefail

hint="${FAILURE_HINT:+ $FAILURE_HINT}"
image="$IMAGE_NAME:$IMAGE_TAG"

if ! digest=$(az acr repository show \
  --name "$REGISTRY" \
  --image "$image" \
  --query digest \
  --output tsv); then
  echo "::error::$image is not in $REGISTRY. Nothing publishes an image here, so it has to have been pushed first.$hint"
  exit 1
fi
if ! printf '%s' "$digest" | grep -Eq '^sha256:[0-9a-f]{64}$'; then
  echo "::error::$image resolved to '$digest', which is not a manifest digest.$hint"
  exit 1
fi
if [ -n "${EXPECTED_DIGEST:-}" ] && [ "$digest" != "$EXPECTED_DIGEST" ]; then
  echo "::error::$image now names $digest, but this release published $EXPECTED_DIGEST. The tag was moved after it was published, so releasing it would not deploy what was tested.$hint"
  exit 1
fi
echo "$image is $digest"
echo "digest=$digest" >> "$GITHUB_OUTPUT"
