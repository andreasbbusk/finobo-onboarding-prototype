import assert from 'node:assert/strict'
import { test } from 'node:test'

import {
  anchors,
  check,
  checkClaudeFiles,
  checkIndexes,
  checkMcp,
  checkPins,
  checkSymlinks,
  checkWorkflows,
  links,
  slug,
  UNPINNED_INTENT as unpinned,
} from './check-agent-docs.mjs'

test('slug follows GitHub: lowercase, punctuation dropped, each space a hyphen', () => {
  assert.equal(slug('Deep reference'), 'deep-reference')
  assert.equal(slug('The sandbox caveat — read this'), 'the-sandbox-caveat--read-this')
  assert.equal(slug('`apiFetch` & co_op-2.0'), 'apifetch--co_op-20')
  assert.equal(slug('Gå på æblet'), 'gå-på-æblet')
  // Decomposed å (a + combining ring) keeps its mark.
  assert.equal(slug('Ga\u030a'), 'ga\u030a')
})

test('anchors number duplicate headings and ignore fenced code', () => {
  const doc = ['# Setup', '## Setup', '```', '# Not a heading', '```', '## [Link](x.md) text']
  assert.deepEqual([...anchors(doc.join('\n'))], ['setup', 'setup-1', 'link-text'])
})

test('a generated duplicate slug is taken, like github-slugger', () => {
  assert.deepEqual([...anchors('# A\n# A-1\n# A\n# A-1')], ['a', 'a-1', 'a-2', 'a-1-1'])
})

test('links skip inline code and fenced code', () => {
  const doc = ['[a](a.md) `[b](b.md)`', '~~~', '[c](c.md)', '~~~', '[`d`](d.md#x)']
  assert.deepEqual(
    links(doc.join('\n')).map(({ target }) => target),
    ['a.md', 'd.md#x'],
  )
})

const files = {
  'AGENTS.md': '# Root\n\n### Nested AGENTS.md\n\n- [api](apps/api/AGENTS.md)\n\n## Later\n',
  'apps/api/AGENTS.md':
    '# api\n\n## Nested AGENTS.md\n\n- [src](src/AGENTS.md)\n- [deep](tests/x/AGENTS.md)\n',
  'apps/api/src/AGENTS.md': '# src\n',
  'apps/api/tests/x/AGENTS.md': '# x\n',
}
const read = (file) => files[file]

test('each nested AGENTS.md is indexed by its closest ancestor with an index', () => {
  assert.deepEqual(checkIndexes(Object.keys(files), read), [])
})

test('a missing index entry is reported against that ancestor', () => {
  const withWeb = { ...files, 'apps/web/AGENTS.md': '# web\n', 'apps/api/src/y/AGENTS.md': '' }
  assert.deepEqual(
    checkIndexes(Object.keys(withWeb), (file) => withWeb[file]),
    [
      'apps/web/AGENTS.md: not linked from the Nested AGENTS.md section of AGENTS.md',
      'apps/api/src/y/AGENTS.md: not linked from the Nested AGENTS.md section of apps/api/AGENTS.md',
    ],
  )
})

test('a link outside the Nested AGENTS.md section does not count', () => {
  const moved = {
    ...files,
    'AGENTS.md': '# Root\n\n- [api](apps/api/AGENTS.md)\n\n### Nested AGENTS.md\n\n## Later\n',
  }
  assert.deepEqual(
    checkIndexes(Object.keys(moved), (file) => moved[file]),
    ['apps/api/AGENTS.md: not linked from the Nested AGENTS.md section of AGENTS.md'],
  )
})

test('check reports broken links, unindexed AGENTS.md and the unpinned Intent CLI', () => {
  const tree = {
    'AGENTS.md': '# Root\n\n## Nested AGENTS.md\n\n- [api](apps/api/AGENTS.md)\n',
    'apps/api/AGENTS.md':
      '# api\n\n## Setup\n\n[missing](gone.md) [bad](../../docs/x.md#nope) ' +
      '[web](https://example.com/a.md) [pct](100%.md)\n',
    'apps/web/AGENTS.md':
      '# web\n\n[up](../../docs/x.md#good) [root](/docs/) [sp](../../docs/a%20b.md)\n',
    'docs/x.md': '# Good\n',
    'docs/a b.md': `npx ${unpinned}\n`,
    'plans/p.md': `[broken](nowhere.md) ${unpinned}\n`,
    'vendored/s.md': '[broken](nowhere.md)\n',
  }
  assert.deepEqual(
    check(Object.keys(tree), (file) => tree[file], ['plans/', 'vendored/']),
    [
      'apps/api/AGENTS.md:5: link target gone.md does not exist',
      'apps/api/AGENTS.md:5: no heading for #nope in docs/x.md',
      'apps/api/AGENTS.md:5: link target 100%.md is not valid percent-encoding',
      'apps/web/AGENTS.md: not linked from the Nested AGENTS.md section of AGENTS.md',
      `docs/a b.md: names ${unpinned}; pin the Intent version`,
    ],
  )
})

test('a fence closes only on a line holding nothing but the fence', () => {
  const doc = ['```', '```markdown', '[inside](inside.md)', '``` ', '[after](after.md)']
  assert.deepEqual(
    links(doc.join('\n')).map(({ target }) => target),
    ['after.md'],
  )
})

test('anchors are compared percent-decoded', () => {
  const tree = {
    'a.md': '# Gå\n\n[ok](#g%C3%A5) [wrong](#g%C3%A6) [bad](#g%E0%A4%A)\n',
  }
  assert.deepEqual(
    check(Object.keys(tree), (file) => tree[file], []),
    [
      'a.md:3: no heading for #gæ in a.md',
      'a.md:3: link target #g%E0%A4%A is not valid percent-encoding',
    ],
  )
})

test('a Node or pnpm version written outside its one source is reported', () => {
  const tree = {
    '.nvmrc': '26\n',
    'package.json': '{ "packageManager": "pnpm@12.11.2+sha512.abc" }',
    '.github/workflows/a.yml': 'with:\n  node-version: 26\n  node-version-file: .nvmrc\n',
    Dockerfile: 'FROM node:26.1-slim\n# Node 25+ dropped corepack\nRUN npm i -g pnpm@12\n',
    'docs/a.md': 'Node ≥26, `@types/node` 26.6.6, node_modules 26, Node 260\nuse 12.11.2\n',
    'docs/CHANGELOG.md': 'Node 26\n',
    'plans/p.md': 'Node 26\n',
    'vendored/s.md': 'Node 26\n',
    'src/x.ts': 'const node = 26\n',
  }
  const node = '.nvmrc is its one source (root AGENTS.md, Toolchain)'
  const pnpm = 'packageManager in package.json is its one source (root AGENTS.md, Toolchain)'
  assert.deepEqual(
    checkPins(Object.keys(tree), (file) => tree[file], ['plans/', 'vendored/']),
    [
      `.github/workflows/a.yml:2: hardcodes the Node version; ${node}`,
      `Dockerfile:3: hardcodes the pnpm version; ${pnpm}`,
      `docs/a.md:1: hardcodes the Node version; ${node}`,
      `docs/a.md:2: hardcodes the pnpm version; ${pnpm}`,
    ],
  )
})

test('a tracked CLAUDE.md, CLAUDE.local.md or .claude/rules/ file is reported', () => {
  assert.deepEqual(
    checkClaudeFiles([
      'AGENTS.md',
      'apps/CLAUDE.md',
      'CLAUDE.local.md',
      '.claude/rules/a.md',
      'docs/claude.md',
    ]),
    [
      'apps/CLAUDE.md: never track a CLAUDE.md or CLAUDE.local.md; it hides every AGENTS.md from Claude Code (root AGENTS.md, Agent config)',
      'CLAUDE.local.md: never track a CLAUDE.md or CLAUDE.local.md; it hides every AGENTS.md from Claude Code (root AGENTS.md, Agent config)',
      '.claude/rules/a.md: never use .claude/rules/; put the rule in the nearest AGENTS.md (root AGENTS.md, Agent config)',
    ],
  )
})

test('.claude/skills is the one symlink bridge and lint-staged skips every tracked symlink', () => {
  const tree = {
    '.claude/skills': '../.agents/skills',
    'docs/link': 'x',
    'package.json': '{ "lint-staged": { "!(skills)": "prettier --write" } }',
  }
  const read = (file) => tree[file]
  assert.deepEqual(checkSymlinks(Object.keys(tree), read, new Set(['.claude/skills'])), [])
  assert.deepEqual(
    checkSymlinks(
      [...Object.keys(tree), '.claude/skills/x/SKILL.md'],
      read,
      new Set(['docs/link']),
    ),
    [
      '.claude/skills: must be a symlink to ../.agents/skills (.agents/AGENTS.md)',
      '.claude/skills/x/SKILL.md: no real file under .claude/skills/; put skills in .agents/skills/ (.agents/AGENTS.md)',
      'docs/link: a tracked symlink, but lint-staged glob !(skills) matches it; exclude it (.agents/AGENTS.md)',
    ],
  )
})

test('when MCP configs are present, all three must declare the same servers', () => {
  assert.deepEqual(
    checkMcp([], () => assert.fail('no config should be read')),
    [],
  )
  const json = (...names) =>
    JSON.stringify({ mcpServers: Object.fromEntries(names.map((n) => [n, {}])) })
  const tree = {
    '.mcp.json': json('atlassian', 'hubspot'),
    '.cursor/mcp.json': json('hubspot', 'atlassian'),
    '.codex/config.toml':
      '[mcp_servers.atlassian]\nurl = "x"\n\n[mcp_servers."hubspot"]\n[mcp_servers.hubspot.env]\n',
  }
  assert.deepEqual(
    checkMcp(Object.keys(tree), (file) => tree[file]),
    [],
  )
  tree['.cursor/mcp.json'] = json('atlassian')
  assert.deepEqual(
    checkMcp(Object.keys(tree), (file) => tree[file]),
    [
      '.cursor/mcp.json: declares MCP servers atlassian but .mcp.json declares atlassian, hubspot; all three carry the same (root AGENTS.md, Agent config)',
    ],
  )
  assert.deepEqual(
    checkMcp(['.mcp.json'], (file) => tree[file]),
    [
      '.cursor/mcp.json: missing (root AGENTS.md, Agent config)',
      '.codex/config.toml: missing (root AGENTS.md, Agent config)',
    ],
  )
})

test('workflow files are named after their name: and ci.yml jobs are {surface}-{verb}', () => {
  const tree = {
    '.github/workflows/ci.yml': [
      'name: ci',
      'jobs:',
      '  api-test:',
      '    name: api-test',
      '    steps:',
      '      - name: Build',
      '  lint:',
      '    name: eslint',
      '  web-image:',
      'env:',
      '  repo-x: 1',
    ].join('\n'),
    '.github/workflows/release.yml':
      "name: 'release-staging'\njobs:\n  deploy:\n    name: deploy\n",
    '.github/scripts/x.yml': 'name: other\n',
  }
  assert.deepEqual(
    checkWorkflows(Object.keys(tree), (file) => tree[file]),
    [
      '.github/workflows/ci.yml: job lint (name: eslint) must be {surface}-{verb}, id and name: the same (root AGENTS.md, Conventions)',
      '.github/workflows/ci.yml: job web-image (name: none) must be {surface}-{verb}, id and name: the same (root AGENTS.md, Conventions)',
      '.github/workflows/release.yml: name: release-staging does not match the file name (root AGENTS.md, Conventions)',
    ],
  )
})
