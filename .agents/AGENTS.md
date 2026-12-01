# AGENTS.md — .agents

Rules for the project skills in `.agents/skills/` and how each agent reaches them.

Skills live in `.agents/skills/<name>/SKILL.md`, which Codex and Cursor read natively.
Vendored ones come in through the skills installer and are pinned by `skills-lock.json`.
Claude Code (as of 2.1.284) finds project skills only under `.claude/skills/`, so
`.claude/skills` is a symlink to `../.agents/skills`, the one bridge left. Never create a
real skill directory under `.claude/skills/`; if the link is lost,
`ln -s ../.agents/skills .claude/skills`. Two costs come with it: a native-Windows clone
without `core.symlinks` gets a text file there and no project skills, and Prettier refuses
an explicitly passed symlink before it ever reads `.prettierignore`, so listing `skills` there
would not help — the root `lint-staged` glob excludes it instead. A new tracked symlink needs
the same exclusion. `pnpm check:agent-docs` enforces the link and the exclusion.

Before vendoring a skill, check it does not ship its own `AGENTS.md`: Claude Code
injects one as project instructions whenever it reads a file in that skill's folder.

Every skill's `description` is loaded into every session, so keep it to one or two short
sentences: what the skill does and when to use it. Detailed TRIGGER and SKIP conditions go
in a `## When to use` section at the top of the skill body.
