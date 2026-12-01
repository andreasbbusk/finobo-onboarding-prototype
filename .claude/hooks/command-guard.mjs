// Holds Bash commands to rules an agent must follow every time, not only when it remembers the
// skill. Denies a PR opened without --draft (pull-request skill) and dotnet build|test|format|run
// outside apps/api (apps/api/AGENTS.md). Asks the user before `gh pr ready` (pull-request skill)
// and the `preview` label (stacked-pull-requests skill): both are the user's call, which only
// they can confirm. Wired as a PreToolUse(Bash) hook in .claude/settings.json; prints the
// decision with its reason, nothing otherwise.
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'

const { cwd, tool_input } = JSON.parse(readFileSync(0, 'utf8'))

// The command line as a list of simple commands, each a list of words with quotes removed.
// Splits at unquoted ; & | ( ) and newlines, so a word inside a quoted --body never counts as a
// flag and a `cd` applies to the commands after it. ( and ) come out as commands of their own,
// so a subshell's `cd` ends with it, and a heredoc's body is skipped as the data it is.
function parse(line) {
  const commands = [[]]
  let word = null
  let quote = null
  const heredocs = []
  const end = () => {
    if (word !== null) commands.at(-1).push(word)
    word = null
  }
  const split = (paren) => {
    end()
    if (paren) commands.push([paren])
    commands.push([])
  }
  for (let i = 0; i < line.length; i++) {
    const ch = line[i]
    const heredoc = !quote && ch === '<' && /^<<(-?)\s*(['"]?)(\w+)\2/.exec(line.slice(i))
    if (ch === '\\' && quote !== "'") {
      word = (word ?? '') + (line[++i] ?? '')
    } else if (quote) {
      if (ch === quote) quote = null
      else word += ch
    } else if (ch === '"' || ch === "'") {
      quote = ch
      word ??= ''
    } else if (line.startsWith('<<<', i)) {
      word = (word ?? '') + '<<<'
      i += 2
    } else if (heredoc) {
      end()
      heredocs.push({ delimiter: heredoc[3], tabs: heredoc[1] === '-' })
      i += heredoc[0].length - 1
    } else if (ch === '\n' && heredocs.length) {
      split()
      // Each body runs from the next line to a line holding only its delimiter.
      for (const { delimiter, tabs } of heredocs.splice(0)) {
        while (i < line.length) {
          const next = line.indexOf('\n', i + 1)
          const stop = next === -1 ? line.length : next
          const body = line.slice(i + 1, stop)
          i = stop
          if ((tabs ? body.replace(/^\t+/, '') : body) === delimiter) break
        }
      }
    } else if (ch === '(' || ch === ')') {
      split(ch)
    } else if (';&|\n'.includes(ch)) {
      split()
    } else if (/\s/.test(ch)) {
      end()
    } else {
      word = (word ?? '') + ch
    }
  }
  end()
  // Drop leading VAR=value assignments, as in `GH_TOKEN=… gh pr create`.
  for (const words of commands) while (/^\w+=/.test(words[0])) words.shift()
  return commands.filter((words) => words.length > 0)
}

const labels = (words) =>
  words.flatMap((w, i) =>
    ['--label', '-l', '--add-label'].includes(w)
      ? (words[i + 1] ?? '').split(',')
      : /^--(add-)?label=/.test(w)
        ? w.split('=')[1].split(',')
        : [],
  )

function check(words, dir) {
  const [tool, noun, verb] = words
  if (
    tool === 'gh' &&
    noun === 'pr' &&
    verb === 'create' &&
    !words.some((w) => /^(--draft|-d)$/.test(w))
  )
    return [
      'deny',
      'Open every PR as a draft: re-run `gh pr create` with `--draft` (pull-request skill, Draft-by-default policy). A ready PR requests CODEOWNERS review at once; the user marks it ready when it is reviewable.',
    ]
  if (tool === 'gh' && noun === 'pr' && verb === 'ready' && !words.includes('--undo'))
    return [
      'ask',
      'Marks the PR ready for review, which requests CODEOWNERS review at once. Allow it only if you asked for this PR to be marked ready.',
    ]
  if (
    tool === 'gh' &&
    ['pr', 'issue'].includes(noun) &&
    ['create', 'edit'].includes(verb) &&
    labels(words).includes('preview')
  )
    return [
      'ask',
      'Adds the `preview` label, which deploys a preview to dev; dev holds five at most. Allow it only if you asked for a preview of this PR.',
    ]
  if (
    tool === 'dotnet' &&
    ['build', 'test', 'format', 'run'].includes(noun) &&
    !/(^|\/)apps\/api(\/|$)/.test(dir)
  )
    return [
      'deny',
      `Run \`dotnet ${noun}\` from apps/api, as \`cd apps/api && dotnet ${noun} …\` (apps/api/AGENTS.md, Commands). global.json is found by walking up from the working directory, so from ${dir} it goes unread even with the solution path spelled out, and the run fails or runs no tests (docs/api/reference/toolchain.md).`,
    ]
}

// The first deny wins over an earlier ask: asking would let the denied command through.
let dir = cwd
const dirs = []
let decision
for (const words of parse(tool_input?.command ?? '')) {
  if (words[0] === '(') dirs.push(dir)
  else if (words[0] === ')') dir = dirs.pop() ?? dir
  else if ((words[0] === 'cd' || words[0] === 'pushd') && words[1]) dir = resolve(dir, words[1])
  const found = check(words, dir)
  if (found && (!decision || found[0] === 'deny')) decision = found
  if (decision?.[0] === 'deny') break
}
if (decision) {
  const [permissionDecision, permissionDecisionReason] = decision
  console.log(
    JSON.stringify({
      hookSpecificOutput: {
        hookEventName: 'PreToolUse',
        permissionDecision,
        permissionDecisionReason,
      },
    }),
  )
}
