#!/usr/bin/env bash
# The variable check that opens the deploy, migrations and publish workflows, before azure/login.
# Reads AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID, AZURE_CONTAINER_REGISTRY and GITHUB_ENVIRONMENT.
set -euo pipefail

stripped() {
  printf '%s' "$1" | tr -d '[:space:]'
}

missing=()
padded=()
for name in AZURE_CLIENT_ID AZURE_TENANT_ID AZURE_SUBSCRIPTION_ID AZURE_CONTAINER_REGISTRY; do
  value="${!name:-}"
  trimmed="$(stripped "$value")"
  if [ -z "$trimmed" ]; then
    missing+=("$name")
  elif [ "$trimmed" != "$value" ]; then
    padded+=("$name")
  fi
done
if [ "${#missing[@]}" -gt 0 ]; then
  echo "::error::GitHub Environment '${GITHUB_ENVIRONMENT}' is missing required variables: ${missing[*]}"
  echo "Set them under Settings → Environments → ${GITHUB_ENVIRONMENT} (Variables, not secrets)."
  echo "Required: AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID, AZURE_CONTAINER_REGISTRY"
  echo "AZURE_CONTAINER_REGISTRY is the registry name only (e.g. crplatformfinobo), not *.azurecr.io"
  exit 1
fi
# Reject whitespace: azure/login trims it, so a padded value fails later in
# `az acr login` or an image reference, without naming the variable.
if [ "${#padded[@]}" -gt 0 ]; then
  for name in "${padded[@]}"; do
    value="${!name:-}"
    trimmed="$(stripped "$value")"
    echo "::error::GitHub Environment '${GITHUB_ENVIRONMENT}' variable ${name} carries whitespace: ${#value} characters, ${#trimmed} once it is stripped. Edit it under Settings → Environments → ${GITHUB_ENVIRONMENT} and remove the space."
  done
  exit 1
fi
