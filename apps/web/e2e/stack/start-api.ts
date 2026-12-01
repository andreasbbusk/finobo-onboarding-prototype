/** Playwright's `webServer` command for the API: a fresh database first, so a green `/health` means it is ready. */
import { spawn } from 'node:child_process'
import path from 'node:path'

import { API_ENVIRONMENT, BANKS, COMPOSE_ENVIRONMENT, DATABASE } from './settings.ts'

const API_DIR = path.resolve(import.meta.dirname, '../../../api')
const REPO_ROOT = path.resolve(API_DIR, '../..')

// `down` ignores a profiled service unless its profile is active.
const COMPOSE = [
  'compose',
  '--project-name',
  DATABASE.composeProject,
  '--file',
  path.join(REPO_ROOT, 'docker-compose.yml'),
  '--profile',
  'database',
] as const

interface RunOptions {
  cwd?: string
  env?: Record<string, string>
}

// .NET reads `Section__Key` variables as configuration, and the Sentry SDK reads `SENTRY_*` itself,
// so a real key from the developer's shell must not reach the test API.
const SHELL_ENVIRONMENT = Object.fromEntries(
  Object.entries(process.env).filter(
    ([name]) => !name.includes('__') && !name.startsWith('SENTRY_'),
  ),
)

function run(command: string, args: readonly string[], options: RunOptions = {}): Promise<void> {
  return new Promise((resolve, reject) => {
    const child = spawn(command, args, {
      cwd: options.cwd,
      env: { ...SHELL_ENVIRONMENT, ...options.env },
      stdio: 'inherit',
    })
    child.on('error', reject)
    child.on('exit', (code) =>
      code === 0 ? resolve() : reject(new Error(`${command} ${args.join(' ')} exited ${code}`)),
    )
  })
}

async function prepareDatabase(): Promise<void> {
  const env = COMPOSE_ENVIRONMENT
  await run('docker', [...COMPOSE, 'down', '--volumes', '--remove-orphans'], { env })
  await run('docker', [...COMPOSE, 'up', '--detach', '--wait', 'postgres'], { env })
  await run('dotnet', ['run', '--project', 'tools/FinoboPlatform.Migrator', '--', '--seed'], {
    cwd: API_DIR,
    env: { ConnectionStrings__Platform: DATABASE.superuser },
  })
  await run('docker', [
    'exec',
    DATABASE.container,
    'psql',
    '--username',
    'postgres',
    '--command',
    `alter role finobo_app with password '${DATABASE.appPassword}'`,
  ])
  // A day ahead, so the list stays fresh past the API's 05:00 refresh and a run never asks HubSpot for one.
  const banks = BANKS.map(
    ({ name, value }) => `('${name}', '${value}', now() + interval '1 day')`,
  ).join(', ')
  await run('docker', [
    'exec',
    DATABASE.container,
    'psql',
    '--username',
    'postgres',
    '--command',
    `insert into platform.bank (name, hubspot_value, updated_at) values ${banks} on conflict (name) do update set hubspot_value = excluded.hubspot_value, updated_at = excluded.updated_at`,
  ])
}

// Without --no-launch-profile, launchSettings.json starts the API as Development on 4001 with real keys.
function serveApi(): void {
  const api = spawn(
    'dotnet',
    ['run', '--no-launch-profile', '--project', 'src/FinoboPlatform.Api'],
    {
      cwd: API_DIR,
      env: { ...SHELL_ENVIRONMENT, ...API_ENVIRONMENT },
      stdio: 'inherit',
    },
  )
  api.on('exit', (code) => process.exit(code ?? 1))
}

await prepareDatabase()
serveApi()
