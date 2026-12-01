// Runs on the HOST (not in the container) before Dev Containers starts the container.
// Pre-creates the files/dirs that docker-compose bind-mounts into the container.
// Without this, Docker creates an empty DIRECTORY instead of a file, and Claude Code fails.
//
// Idempotent — safe to run on every container start.
// Cross-platform — uses Node.js, runs identically on Windows/macOS/Linux.

const { spawnSync } = require('node:child_process')
const fs = require('node:fs')
const path = require('node:path')
const os = require('node:os')

const home = os.homedir()

const targets = [
  // ~/.claude-devcontainer/ — bind-mounted to /home/node/.claude/ in the container.
  // Docker would auto-create this as a directory, but we do it explicitly for clarity.
  { p: path.join(home, '.claude-devcontainer'), kind: 'dir' },
  // ~/.claude-devcontainer.json — bind-mounted to /home/node/.claude.json (the file, not the dir).
  // MUST exist as a file before the bind-mount, otherwise Docker creates a directory instead.
  { p: path.join(home, '.claude-devcontainer.json'), kind: 'file', content: '{}' },
  // ~/.gitconfig-devcontainer/ — bind-mounted to /home/node/.gitconfig.d/ in the container.
  // A directory mount (not a file mount) because Docker on Windows can't atomically
  // replace a bind-mounted file, which is how git config --global writes.
  // GIT_CONFIG_GLOBAL points to the config file inside this directory.
  // autofix: a previous version mounted this as a file — auto-replace if needed.
  { p: path.join(home, '.gitconfig-devcontainer'), kind: 'dir', autofix: true },
  // ~/.claude-keyrings-devcontainer/ — bind-mounted to /home/node/.local/share/keyrings/.
  // Holds the gnome-keyring database where Claude Code's libsecret-backed
  // secureStorage layer keeps sensitive MCP OAuth tokens (e.g. Atlassian).
  // Without this persistent dir, every container rebuild starts with an empty
  // keyring and the tokens have to be re-authorized.
  { p: path.join(home, '.claude-keyrings-devcontainer'), kind: 'dir' },
]

for (const t of targets) {
  let existing
  try {
    existing = fs.lstatSync(t.p)
  } catch (e) {
    if (e.code !== 'ENOENT') throw e
  }

  if (existing) {
    const actualKind = existing.isDirectory() ? 'dir' : existing.isFile() ? 'file' : 'other'
    if (actualKind !== t.kind) {
      if (t.autofix) {
        console.log(`[init.cjs] Replacing ${actualKind} with ${t.kind}: ${t.p}`)
        if (actualKind === 'dir') {
          fs.rmSync(t.p, { recursive: true, force: true })
        } else {
          fs.unlinkSync(t.p)
        }
        // Fall through to create the correct type below.
      } else {
        console.error(`[init.cjs] ERROR: ${t.p} exists as ${actualKind}, but must be a ${t.kind}.`)
        console.error(
          '           This typically happens if a previous container start created the wrong type.',
        )
        console.error(
          `           Delete the path manually and try again: Remove-Item -Recurse -Force "${t.p}"`,
        )
        process.exit(1)
      }
    } else {
      continue
    }
  }

  if (t.kind === 'dir') {
    fs.mkdirSync(t.p, { recursive: true })
    console.log(`[init.cjs] Created directory: ${t.p}`)
  } else {
    fs.writeFileSync(t.p, t.content)
    console.log(`[init.cjs] Created file: ${t.p}`)
  }
}

// macOS, and WSL (where caddy.sh runs Caddy on Windows): serve https://*.finobo.dev from the
// host, in front of the forwarded ports (README, HTTPS dev domains). Caddy keeps running after
// the container stops; `caddy stop` ends it.
if (process.platform === 'darwin' || process.env.WSL_DISTRO_NAME) {
  const caddy = spawnSync('bash', [path.join(__dirname, '../scripts/caddy.sh')], {
    stdio: 'inherit',
  })
  if (caddy.status !== 0) {
    console.warn(
      '[init.cjs] Caddy did not start or its CA is not trusted, so https://*.finobo.dev may not work. localhost ports still work.',
    )
  }
}
