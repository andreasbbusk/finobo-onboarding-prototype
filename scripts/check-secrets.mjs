#!/usr/bin/env node
// The git skill's secret scan (.agents/skills/git/SKILL.md §7.3) over the files it is given:
// lint-staged passes the staged files, CI a pull request's changed files. Fails when a file's
// name looks secret-bearing or its content holds a JWT or a key of a provider the platform uses.
// shortcut: not gitleaks, so a key with no known prefix passes; add a prefix when a provider joins.
import { lstatSync, readFileSync } from 'node:fs'
import { basename } from 'node:path'
import { fileURLToPath } from 'node:url'

// *.env, *.pem, *.key, *.token
const SECRET_EXTENSION = /\.(env|pem|key|token)$/i
// *secret*, *credentials*, *token.*: a file holding one, not code about one (ProxySecret.cs,
// 20260710120000_service_token.sql), so source files are let through.
const SECRET_NAME = /secret|credentials|token\./i
const SOURCE = /\.(cs|sql|[cm]?[jt]sx?|css|md|mdx|bicep|sh|py)$/i
// header.payload.signature, both JSON objects in base64url ({" is eyJ); the signature may be empty.
const JWT = /eyJ[\w-]{10,}\.eyJ[\w-]{10,}\.[\w-]*/
// The prefixed keys of the providers the platform holds secrets for.
const PROVIDER_KEYS = {
  'a HubSpot private-app token': /\bpat-[a-z]{2}\d-[\da-f]{8}(-[\da-f]{4}){3}-[\da-f]{12}\b/,
  'a Resend API key': /\bre_[\dA-Za-z]{8}_[\dA-Za-z]{24}\b/,
  'a Sentry auth token': /\bsntry[su]_[\w+/=]{40,}/,
  'an Anthropic API key': /\bsk-ant-[\w-]{20,}/,
}

export function badName(file) {
  const name = basename(file)
  return SECRET_EXTENSION.test(name) || (SECRET_NAME.test(name) && !SOURCE.test(name))
}

// read returns the file's bytes, or null for what has no text of its own (a symlink).
export function check(files, read) {
  const errors = []
  for (const file of files) {
    if (badName(file)) errors.push(`${file}: the name looks like a secret-bearing file`)
    const bytes = read(file)
    if (!bytes || bytes.includes(0)) continue
    const text = bytes.toString('utf8')
    if (JWT.test(text)) errors.push(`${file}: contains a JWT`)
    for (const [key, pattern] of Object.entries(PROVIDER_KEYS))
      if (pattern.test(text)) errors.push(`${file}: contains ${key}`)
  }
  return errors
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const read = (file) => (lstatSync(file).isFile() ? readFileSync(file) : null)
  const errors = check(process.argv.slice(2), read)
  for (const error of errors) console.error(error)
  if (errors.length) {
    console.error(
      '\ncheck-secrets: keep secrets out of git (git skill §7.3). Unstage the file, or move ' +
        'the value to Key Vault or a gitignored .env file.',
    )
    process.exit(1)
  }
}
