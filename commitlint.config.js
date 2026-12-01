// The commit rules of the `git` skill (.agents/skills/git/SKILL.md §1–4, §6; config-conventional's
// type list is §2's), and nothing more. The commit-msg hook lints each commit; repo-title.yml
// lints the PR title.

// §4 imperative mood: the -ed, -s and -ing forms of the verbs subjects start with most.
const NOT_IMPERATIVE = new Set([
  'added',
  'adds',
  'adding',
  'fixed',
  'fixes',
  'fixing',
  'updated',
  'updates',
  'removed',
  'removes',
  'changed',
  'changes',
  'created',
  'creates',
  'implemented',
  'implements',
])

export default {
  extends: ['@commitlint/config-conventional'],
  plugins: [
    {
      rules: {
        // config-conventional's subject-case lets "Add OAuth" through, being none of its cases.
        'subject-lowercase-start': ({ subject }) => {
          const first = subject?.charAt(0) ?? ''
          return [first === first.toLowerCase(), 'subject must start with a lowercase character']
        },
        'subject-imperative': ({ subject }) => {
          const word = subject?.split(' ')[0].toLowerCase() ?? ''
          return [!NOT_IMPERATIVE.has(word), `subject must be imperative: not "${word}"`]
        },
        // §6. Not parsed.notes: the parser invents a BREAKING CHANGE note for a bare `!`.
        // A PR title (repo-title.yml sets COMMITLINT_PR_TITLE) has no footer, so there a `!` may
        // stand alone; a footer still needs the `!`.
        'breaking-change-marked': ({ header, raw }) => {
          const bang = /^\w+(\([^)]*\))?!:/.test(header ?? '')
          const footer = /^BREAKING[ -]CHANGE: /m.test(raw ?? '')
          return [
            bang === footer || (bang && process.env.COMMITLINT_PR_TITLE === 'true'),
            bang
              ? 'a `!` type needs a BREAKING CHANGE: footer explaining the break'
              : 'a BREAKING CHANGE: footer needs a `!` after the type, e.g. feat(api)!:',
          ]
        },
      },
    },
  ],
  rules: {
    // §4: lowercase start, imperative, no trailing period (from config-conventional), ≤ 72 chars
    'subject-case': [0],
    'subject-lowercase-start': [2, 'always'],
    'subject-imperative': [2, 'always'],
    'header-max-length': [2, 'always', 72],
    'breaking-change-marked': [2, 'always'],
    // §5 wraps the body at "~72", a guide, so config-conventional's hard 100 goes.
    'body-max-line-length': [0],
    'footer-max-line-length': [0],
  },
}
