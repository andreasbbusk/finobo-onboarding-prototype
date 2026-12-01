#!/usr/bin/env node
// Turns the agent rules that a script can check into failures. Fails when, over tracked files:
// 1. a relative Markdown link points at a missing file or a heading that is not there;
// 2. a nested AGENTS.md is missing from the Nested AGENTS.md index of its closest ancestor
//    AGENTS.md that has one;
// 3. a file outside plans/ names the unpinned TanStack Intent CLI;
// 4. a workflow, Dockerfile, devcontainer file or Markdown doc hardcodes the Node version
//    (.nvmrc is its one source) or the pnpm version (packageManager in package.json);
// 5. a CLAUDE.md, CLAUDE.local.md or anything under .claude/rules/ is tracked;
// 6. .claude/skills is not a symlink to ../.agents/skills, or a lint-staged glob matches a
//    tracked symlink;
// 7. .mcp.json, .cursor/mcp.json and .codex/config.toml declare different MCP servers;
// 8. a workflow file is not named after its `name:`, or a ci.yml job's id and `name:` are
//    not the same `{surface}-{verb}`.
import { execFileSync } from 'node:child_process'
import { lstatSync, readFileSync, readlinkSync } from 'node:fs'
import { dirname, matchesGlob, posix } from 'node:path'
import { fileURLToPath } from 'node:url'

// Split so this file does not match its own rule.
export const UNPINNED_INTENT = '@tanstack/intent' + '@latest'
// Plans are working notes: neither their links nor their Intent pins are checked.
const PLANS = 'plans/'

export function slug(heading) {
  return heading
    .trim()
    .toLowerCase()
    .replace(/[^\p{L}\p{M}\p{N}\p{Pc} -]/gu, '')
    .replace(/ /g, '-')
}

// Fenced code blocks become blank lines, so line numbers survive.
function stripFences(text) {
  let fence = null
  return text
    .split('\n')
    .map((line) => {
      const marker = line.match(/^\s{0,3}(`{3,}|~{3,})/)?.[1]
      if (fence) {
        // CommonMark: a closing fence has nothing after it but spaces or tabs.
        const close = line.match(/^\s{0,3}(`{3,}|~{3,})[ \t]*$/)?.[1]
        if (close && close[0] === fence[0] && close.length >= fence.length) fence = null
        return ''
      }
      if (marker) {
        fence = marker
        return ''
      }
      return line
    })
    .join('\n')
}

const stripInlineCode = (line) => line.replace(/(`+)(?:(?!\1)[^`]|`(?!\1))*?\1/g, '')

export function anchors(markdown) {
  const seen = new Map()
  const result = new Set()
  for (const line of stripFences(markdown).split('\n')) {
    const text = line.match(/^\s{0,3}#{1,6}\s+(.*?)(?:\s+#+)?\s*$/)?.[1]
    if (text === undefined) continue
    // Rendered text: link targets, backticks and HTML tags do not reach the slug.
    const base = slug(text.replace(/\[([^\]]*)\]\([^)]*\)/g, '$1').replace(/<[^>]+>/g, ''))
    // As github-slugger: a generated `a-1` is taken too, so a later literal `A-1` heading gets `a-1-1`.
    let anchor = base
    while (seen.has(anchor)) {
      seen.set(base, seen.get(base) + 1)
      anchor = `${base}-${seen.get(base)}`
    }
    seen.set(anchor, 0)
    result.add(anchor)
  }
  return result
}

export function links(markdown) {
  const found = []
  stripFences(markdown)
    .split('\n')
    .forEach((line, index) => {
      for (const match of stripInlineCode(line).matchAll(
        /\]\(\s*<?([^)\s>]+)>?(?:\s+"[^"]*")?\s*\)/g,
      )) {
        found.push({ target: match[1], line: index + 1 })
      }
    })
  return found
}

// The `## Nested AGENTS.md` (any level) section of an AGENTS.md, as repo paths it links,
// or null when the file has no such section.
export function nestedIndex(file, markdown) {
  const lines = stripFences(markdown).split('\n')
  const start = lines.findIndex((line) => /^#{2,6}\s+Nested AGENTS\.md\s*$/.test(line))
  if (start === -1) return null
  const level = lines[start].match(/^#+/)[0].length
  const section = []
  for (const line of lines.slice(start + 1)) {
    const heading = line.match(/^#+(?=\s)/)
    if (heading && heading[0].length <= level) break
    section.push(line)
  }
  return new Set(
    links(section.join('\n')).map(({ target }) => posix.join(posix.dirname(file), target)),
  )
}

export function checkIndexes(agentsFiles, read) {
  const indexes = new Map(agentsFiles.map((file) => [file, nestedIndex(file, read(file))]))
  const errors = []
  for (const file of agentsFiles) {
    if (file === 'AGENTS.md') continue
    let owner
    for (let dir = posix.dirname(file); dir !== '.' && !owner;) {
      dir = posix.dirname(dir)
      const candidate = dir === '.' ? 'AGENTS.md' : `${dir}/AGENTS.md`
      if (indexes.get(candidate)) owner = candidate
    }
    if (!owner) errors.push(`${file}: no ancestor AGENTS.md has a Nested AGENTS.md section`)
    else if (!indexes.get(owner).has(file))
      errors.push(`${file}: not linked from the Nested AGENTS.md section of ${owner}`)
  }
  return errors
}

function vendoredSkillDirs(root) {
  const lock = JSON.parse(readFileSync(`${root}/skills-lock.json`, 'utf8'))
  return Object.keys(lock.skills).map((name) => `.agents/skills/${name}/`)
}

// The repo path and decoded heading a relative link in `file` points at. Throws URIError on
// bad percent-encoding.
function resolveLinkTarget(file, target) {
  const [rawPath, rawAnchor] = target.split('#', 2)
  const path = decodeURIComponent(rawPath)
  // Browsers percent-decode the fragment before matching a heading id.
  const anchor = rawAnchor && decodeURIComponent(rawAnchor)
  const resolved = !path
    ? file
    : path.startsWith('/')
      ? path.slice(1).replace(/\/$/, '')
      : posix.join(posix.dirname(file), path).replace(/\/$/, '')
  return { resolved, anchor }
}

export function checkLinks(tracked, read, skipped) {
  const existing = new Set(tracked)
  for (const file of tracked) {
    for (let dir = posix.dirname(file); dir !== '.'; dir = posix.dirname(dir)) existing.add(dir)
  }
  const anchorCache = new Map()
  const anchorsOf = (file) => {
    if (!anchorCache.has(file)) anchorCache.set(file, anchors(read(file)))
    return anchorCache.get(file)
  }
  const errors = []
  for (const file of tracked) {
    if (!file.endsWith('.md') || skipped.some((prefix) => file.startsWith(prefix))) continue
    for (const { target, line } of links(read(file))) {
      if (/^[a-z][a-z0-9+.-]*:/i.test(target)) continue
      let resolvedTarget
      try {
        resolvedTarget = resolveLinkTarget(file, target)
      } catch {
        errors.push(`${file}:${line}: link target ${target} is not valid percent-encoding`)
        continue
      }
      const { resolved, anchor } = resolvedTarget
      if (!existing.has(resolved)) {
        errors.push(`${file}:${line}: link target ${target} does not exist`)
      } else if (anchor && resolved.endsWith('.md') && !anchorsOf(resolved).has(anchor)) {
        errors.push(`${file}:${line}: no heading for #${anchor} in ${resolved}`)
      }
    }
  }
  return errors
}

export function check(tracked, read, skipped) {
  const agentsFiles = tracked.filter(
    (file) => posix.basename(file) === 'AGENTS.md' && !file.startsWith('.agents/skills/'),
  )
  return [
    ...checkLinks(tracked, read, skipped),
    ...checkIndexes(agentsFiles, read),
    ...tracked
      .filter((file) => !file.startsWith(PLANS) && read(file).includes(UNPINNED_INTENT))
      .map((file) => `${file}: names ${UNPINNED_INTENT}; pin the Intent version`),
  ]
}

const escapeRegExp = (text) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

// A tool name followed closely by the pinned major (`Node ≥26`, `node-version: 26`, `pnpm@12`),
// or the full version wherever it appears.
function pinPattern(name, version) {
  const major = escapeRegExp(version.split('.')[0])
  const full = version.includes('.') ? `|(?<![\\d.])${escapeRegExp(version)}(?![\\d.])` : ''
  return new RegExp(`(?<![\\w/@.-])${name}(?![\\w/-])[^\\d\\n]{0,12}?v?${major}(?!\\d)${full}`, 'i')
}

const pinScope = (file) =>
  file.startsWith('.github/workflows/') ||
  /(^|\/)Dockerfile[^/]*$/.test(file) ||
  file.endsWith('.md')

// Root AGENTS.md, Toolchain: one source per fact, so an upgrade touches one file.
export function checkPins(tracked, read, skipped) {
  const pins = [
    {
      tool: 'Node',
      source: '.nvmrc',
      pattern: pinPattern('node(?:js|[-_]version)?', read('.nvmrc').trim().replace(/^v/, '')),
    },
    {
      tool: 'pnpm',
      source: 'packageManager in package.json',
      pattern: pinPattern('pnpm', JSON.parse(read('package.json')).packageManager.split(/[@+]/)[1]),
    },
  ]
  const errors = []
  for (const file of tracked) {
    if (!pinScope(file) || /(^|\/)CHANGELOG[^/]*$/i.test(file)) continue
    if (skipped.some((prefix) => file.startsWith(prefix))) continue
    read(file)
      .split('\n')
      .forEach((line, index) => {
        // An image tag cannot read .nvmrc; the docker ecosystem in dependabot.yml bumps it.
        if (/^\s*FROM\s/i.test(line)) return
        for (const { tool, source, pattern } of pins) {
          if (pattern.test(line))
            errors.push(
              `${file}:${index + 1}: hardcodes the ${tool} version; ${source} is its one source (root AGENTS.md, Toolchain)`,
            )
        }
      })
  }
  return errors
}

// Root AGENTS.md, Agent config: a CLAUDE.md replaces every AGENTS.md for Claude Code, and
// Codex and Cursor do not read .claude/rules/.
export function checkClaudeFiles(tracked) {
  return tracked.flatMap((file) =>
    /^CLAUDE(\.local)?\.md$/.test(posix.basename(file))
      ? [
          `${file}: never track a CLAUDE.md or CLAUDE.local.md; it hides every AGENTS.md from Claude Code (root AGENTS.md, Agent config)`,
        ]
      : file.startsWith('.claude/rules/')
        ? [
            `${file}: never use .claude/rules/; put the rule in the nearest AGENTS.md (root AGENTS.md, Agent config)`,
          ]
        : [],
  )
}

const SKILLS_LINK = '.claude/skills'
const SKILLS_TARGET = '../.agents/skills'

// .agents/AGENTS.md: the one bridge to the skills, and Prettier refuses a symlink it is passed.
// `read` of a symlink gives its target, as git stores it.
export function checkSymlinks(tracked, read, symlinks) {
  const errors = []
  if (!symlinks.has(SKILLS_LINK) || read(SKILLS_LINK) !== SKILLS_TARGET)
    errors.push(`${SKILLS_LINK}: must be a symlink to ${SKILLS_TARGET} (.agents/AGENTS.md)`)
  for (const file of tracked.filter((file) => file.startsWith(`${SKILLS_LINK}/`)))
    errors.push(
      `${file}: no real file under ${SKILLS_LINK}/; put skills in .agents/skills/ (.agents/AGENTS.md)`,
    )
  const config = JSON.parse(read('package.json'))['lint-staged']
  if (!config)
    return [...errors, 'package.json: no lint-staged config to check the symlinks against']
  for (const link of symlinks) {
    for (const glob of Object.keys(config)) {
      // As lint-staged: a glob without a slash matches the base name.
      // shortcut: matchesGlob has no `dot` option, so a symlink named .x passes; switch to
      // picomatch when one is tracked.
      if (matchesGlob(glob.includes('/') ? link : posix.basename(link), glob))
        errors.push(
          `${link}: a tracked symlink, but lint-staged glob ${glob} matches it; exclude it (.agents/AGENTS.md)`,
        )
    }
  }
  return errors
}

const MCP_CONFIGS = ['.mcp.json', '.cursor/mcp.json', '.codex/config.toml']

export function mcpServers(file, text) {
  if (!file.endsWith('.toml')) return Object.keys(JSON.parse(text).mcpServers ?? {}).sort()
  return [...text.matchAll(/^\[mcp_servers\.(?:"([^"]+)"|([\w-]+))\]\s*$/gm)]
    .map((match) => match[1] ?? match[2])
    .sort()
}

// Standalone checkouts can omit MCP configuration. When configured, all three match.
export function checkMcp(tracked, read) {
  const missing = MCP_CONFIGS.filter((file) => !tracked.includes(file))
  if (missing.length === MCP_CONFIGS.length) return []
  if (missing.length)
    return missing.map((file) => `${file}: missing (root AGENTS.md, Agent config)`)
  const [first, ...rest] = MCP_CONFIGS.map((file) => [
    file,
    mcpServers(file, read(file)).join(', '),
  ])
  return rest
    .filter(([, servers]) => servers !== first[1])
    .map(
      ([file, servers]) =>
        `${file}: declares MCP servers ${servers || '(none)'} but ${first[0]} declares ${first[1]}; all three carry the same (root AGENTS.md, Agent config)`,
    )
}

const SURFACE_VERB = /^(?:workspace|api|web|contracts|infra|repo)-[a-z]+$/

// Root AGENTS.md, Conventions.
export function checkWorkflows(tracked, read) {
  const errors = []
  for (const file of tracked.filter((file) => /^\.github\/workflows\/[^/]+\.ya?ml$/.test(file))) {
    const text = read(file)
    const name = text.match(/^name:\s*(['"]?)(.*?)\1\s*$/m)?.[2]
    if (name !== posix.basename(file).replace(/\.ya?ml$/, ''))
      errors.push(
        `${file}: name: ${name} does not match the file name (root AGENTS.md, Conventions)`,
      )
    if (posix.basename(file) !== 'ci.yml') continue
    const jobs = new Map()
    let id = null
    for (const line of text
      .slice(text.search(/^jobs:/m))
      .split('\n')
      .slice(1)) {
      if (/^\S/.test(line)) break
      const job = line.match(/^ {2}([\w-]+):\s*$/)?.[1]
      if (job) jobs.set((id = job), undefined)
      const jobName = line.match(/^ {4}name:\s*(['"]?)(.*?)\1\s*$/)?.[2]
      if (id && jobName !== undefined && jobs.get(id) === undefined) jobs.set(id, jobName)
    }
    for (const [job, jobName] of jobs) {
      // docs/build-infra.md: the shared string is the status-check context.
      if (!SURFACE_VERB.test(job) || jobName !== job)
        errors.push(
          `${file}: job ${job} (name: ${jobName ?? 'none'}) must be {surface}-{verb}, id and name: the same (root AGENTS.md, Conventions)`,
        )
    }
  }
  return errors
}

export function run(root) {
  const entries = execFileSync('git', ['ls-files', '-s', '-z'], { cwd: root, encoding: 'utf8' })
    .split('\0')
    .filter(Boolean)
    .map((entry) => entry.split('\t'))
  const tracked = entries.map(([, file]) => file)
  const symlinks = new Set(
    entries.filter(([meta]) => meta.startsWith('120000')).map(([, file]) => file),
  )
  // A symlink reads as its target, as git stores it; a clone without symlinks has it as text.
  const read = (file) =>
    lstatSync(`${root}/${file}`).isSymbolicLink()
      ? readlinkSync(`${root}/${file}`)
      : readFileSync(`${root}/${file}`, 'utf8')
  const skipped = [PLANS, ...vendoredSkillDirs(root)]
  return [
    ...check(tracked, read, skipped),
    ...checkPins(tracked, read, skipped),
    ...checkClaudeFiles(tracked),
    ...checkSymlinks(tracked, read, symlinks),
    ...checkMcp(tracked, read),
    ...checkWorkflows(tracked, read),
  ]
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const errors = run(dirname(dirname(fileURLToPath(import.meta.url))))
  for (const error of errors) console.error(error)
  if (errors.length) {
    console.error(`\ncheck-agent-docs: ${errors.length} problem(s)`)
    process.exit(1)
  }
  console.log('check-agent-docs: ok')
}
