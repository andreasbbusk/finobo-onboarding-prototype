# Conventions reviewer

**Your question: does this change follow the written conventions of the part of the repo it is
in?**

The conventions differ per app and package. A rule from `apps/api` does not apply in `apps/web`.
For every changed file, apply the `AGENTS.md` files that sit above it, and no others.

- Go through each `AGENTS.md` in your brief section by section and check the changed files against
  it. The "Anti-Patterns" list in `apps/web/AGENTS.md` and the folder and doc-comment conventions
  in `apps/api/src/AGENTS.md` (each with the failure it prevents) are the densest; tests have their own
  file in `apps/api/tests/AGENTS.md`.
- Apply "Code principles" in the root `AGENTS.md` to every changed file, whatever its type:
  workflows, Dockerfiles, config and docs included. Add the pre-finalize checklist of the
  `code-principles-csharp` or `code-principles-typescript` skill, by the language of each file,
  and of `error-handling` where the change raises, catches or reports an error.
- Apply "Conventions" in the root `AGENTS.md`: language of comments and docs, CI job and workflow
  names, plans and docs.
- Check that the change matches how the code next to it does the same thing. When three sibling
  modules do it one way and this one does it another, say which sibling to copy.
- A stale reference the change touches (a deleted app, a deleted plan, a path that points at
  nothing) is fixed in the same file; the root `AGENTS.md` says which ones to distrust.
- For docs, plans and skills: every path, command, count and name in a changed file matches the
  code, not only the edited lines. A plan step that puts a file where nothing applies it is a bug.

Quote the rule and name its file and heading in every finding. If you cannot point at a written
rule or at sibling code that does it differently, it is taste: leave it out.

Not yours: boundaries between apps, packages and layers (Architecture), and layout, tokens and
copy in UI files (UI/UX).
