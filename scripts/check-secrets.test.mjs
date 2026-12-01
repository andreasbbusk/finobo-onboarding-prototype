import assert from 'node:assert/strict'
import { test } from 'node:test'

import { badName, check } from './check-secrets.mjs'

test('secret-bearing file names are rejected', () => {
  for (const file of [
    '.env',
    'apps/web/prod.env',
    'certs/server.pem',
    'id_rsa.key',
    'github.token',
    'access-token.json',
    'token.txt',
    'client_secret.json',
    'config/SECRETS.yaml',
    'gcp-credentials.json',
  ]) {
    assert.equal(badName(file), true, file)
  }
})

test('design tokens, examples and code about secrets pass', () => {
  for (const file of [
    'packages/tokens/src/tokens.css',
    'packages/tokens/package.json',
    'packages/tokens/src/index.ts',
    '.env.example',
    '.devcontainer/.env.mcp.example',
    'apps/api/src/FinoboPlatform.Api/Http/TrustedProxy/ProxySecret.cs',
    'apps/api/src/FinoboPlatform.Core/ServiceTokens/ServiceTokenSecret.cs',
    'apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/20260710120000_service_token.sql',
    'apps/web/src/lib/csrf-token.ts',
    'apps/api/src/FinoboPlatform.Api/Configuration/PlatformAzureCredential.cs',
  ]) {
    assert.equal(badName(file), false, file)
  }
})

// Built at runtime so this file does not hold a JWT itself.
const part = (json) => Buffer.from(JSON.stringify(json)).toString('base64url')
const jwt = `${part({ alg: 'HS256', typ: 'JWT' })}.${part({ sub: '1234567890' })}.c2lnbmF0dXJl`
// Fake keys, joined at runtime for the same reason.
const keys = {
  hubspot: ['pat', 'eu1', '0f1e2d3c-4b5a-6978-8a9b-0c1d2e3f4a5b'].join('-'),
  resend: ['re', 'Ab12Cd34', 'Ef56Gh78Ij90Kl12Mn34Op56'].join('_'),
  sentry: ['sntrys', 'eyJpYXQiOjE3MDAwMDAwMDAuMCwidXJsIjoiaHR0cHMifQ', 'Zm9vYmFy'].join('_'),
  anthropic: ['sk', 'ant', 'api03', 'aB3dE5gH7jK9mN1pQ3sT5vX7'].join('-'),
}

test('check reports names and inline JWTs, skipping binaries and symlinks', () => {
  const tree = {
    'a.ts': Buffer.from(`const token = '${jwt}'\n`),
    'unsigned.json': Buffer.from(`"${jwt.replace(/[^.]*$/, '')}"`),
    // A fixture with an {} payload is not a credential.
    'cases.json': Buffer.from('"Bearer eyJhbGciOiJIUzI1NiJ9.e30.sig" "eyJheader.payload.sig"'),
    'image.png': Buffer.concat([Buffer.from([0]), Buffer.from(jwt)]),
    'link.env': null,
  }
  assert.deepEqual(
    check(Object.keys(tree), (file) => tree[file]),
    [
      'a.ts: contains a JWT',
      'unsigned.json: contains a JWT',
      'link.env: the name looks like a secret-bearing file',
    ],
  )
})

test('check reports provider keys, not look-alikes', () => {
  const tree = {
    'appsettings.json': Buffer.from(`{ "HubSpot": "${keys.hubspot}", "Resend": "${keys.resend}" }`),
    'sentry.sh': Buffer.from(`SENTRY_AUTH_TOKEN=${keys.sentry}`),
    'release.yml': Buffer.from(`key: ${keys.anthropic}`),
    'docs.md': Buffer.from('pat-eu1-… re_render() sk-ant-… sntrys_…'),
  }
  assert.deepEqual(
    check(Object.keys(tree), (file) => tree[file]),
    [
      'appsettings.json: contains a HubSpot private-app token',
      'appsettings.json: contains a Resend API key',
      'sentry.sh: contains a Sentry auth token',
      'release.yml: contains an Anthropic API key',
    ],
  )
})
