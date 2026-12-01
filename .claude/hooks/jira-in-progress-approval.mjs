// Approves one Jira move without a prompt: an issue whose branch is checked out in any
// worktree of this repo, to In Progress. Every other transition gets "ask", which prompts
// even in auto mode. Wired as a PreToolUse hook with onFailure "block" in
// .claude/settings.json, so a crash blocks the call instead of letting it through.
import { execFileSync } from 'node:child_process'
import { readFileSync } from 'node:fs'

const FINOBO_CLOUD_ID = '7f30f264-daba-41f6-a0f6-a8f74c312e3e'
// The In Progress transition in both PLAT and MARKETING, from every status.
const IN_PROGRESS_ID = '21'

const { cwd, tool_input } = JSON.parse(readFileSync(0, 'utf8'))
const { cloudId, issueIdOrKey, transitionId, transitionName, actionSource, ...extra } = tool_input
let worktrees = ''
try {
  worktrees = execFileSync('git', ['-C', cwd, 'worktree', 'list', '--porcelain'], {
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'ignore'],
  })
} catch {
  // Not a git checkout: no keys, so the move falls through to ask on any CLI version.
}
// Every worktree, not just cwd's: the main session moves the issue right after
// `git worktree add -b`, while its own checkout stays on staging.
const keys = [...worktrees.matchAll(/^branch refs\/heads\/\S*?((?:PLAT|MARKETING)-\d+)/gm)].map(
  (match) => match[1],
)

const toInProgress = transitionId === IN_PROGRESS_ID && transitionName === undefined
const allow =
  keys.includes(issueIdOrKey) &&
  cloudId === FINOBO_CLOUD_ID &&
  toInProgress &&
  Object.keys(extra).length === 0

console.log(
  JSON.stringify({
    hookSpecificOutput: {
      hookEventName: 'PreToolUse',
      permissionDecision: allow ? 'allow' : 'ask',
      permissionDecisionReason: allow
        ? 'Moves an issue whose branch is checked out in a worktree to In Progress.'
        : 'Only an issue whose branch is checked out in a worktree is moved to In Progress automatically.',
    },
  }),
)
