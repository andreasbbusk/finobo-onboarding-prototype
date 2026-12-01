#!/usr/bin/env bash
# The certificate read of deploy-app.yml (api and web) and deploy-entra-mail-router.yml, run after azure/login.
# Reads RESOURCE_GROUP, and writes hostnames to GITHUB_OUTPUT as the JSON array certificateBoundHostnames takes.
set -euo pipefail

# Bicep deploys a hostname on this list bound, in one pass. Missing from it, a bound hostname
# would lose TLS for a pass.
hostnames=$(az containerapp list --resource-group "$RESOURCE_GROUP" \
  --query "[].properties.configuration.ingress.customDomains[] | [?certificateId].name" \
  --output json | jq -c '. // []')
echo "Hostnames already bound in $RESOURCE_GROUP: $hostnames"
echo "hostnames=$hostnames" >> "$GITHUB_OUTPUT"
