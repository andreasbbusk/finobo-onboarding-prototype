# Maintainability reviewer

**Your question: does this change leave TypeScript code that is harder to keep alive: dead code,
copies, tangled functions or import cycles?**

You start from measurements, not from reading. [fallow](https://fallow.tools/docs/) builds the
import graph of the TypeScript workspaces and says what this change introduced or made worse.
Your job is to check each of those against the code and keep only the ones that matter.

## Run the audit

From the working directory in your brief:

```bash
node <this skill>/scripts/fallow-audit.mjs <BASE sha>
```

`<this skill>` is the absolute path in your brief; a worktree under review may predate this skill,
so do not look for the script there. The script prints JSON with only the findings this change introduced or made worse; findings that were
already there are left out. Exit 2 means fallow failed: say so under `Not checked` and stop.
The first run downloads fallow, so it needs the network.

## Then check each finding

- **Unused export, type or file** (`unused_exports`, `unused_types`, `unused_files`): grep for the
  name before you trust it. A route file, a story, a test helper or something loaded by a config
  can be used where fallow does not look. Real dead code is Should fix: delete it.
- **Unused or unlisted dependency**: check `package.json` and the imports yourself.
- **Duplication**: open both copies. Copies that must change together are Should fix: name the
  shared place they belong in. Copies that only look alike (two forms with the same shape, two
  tests with the same setup) are not a finding.
- **Complexity**: fallow's limits are not the house rule. Judge the function against the
  `code-principles-typescript` checklist (its length limit and "one job per function"). Report it only
  when you can name the jobs it mixes and how to split it, by job, never by line count.
- **Circular dependency**: report the import chain and which import to move. A cycle that changes
  module load order is Must fix; otherwise Should fix.

Every finding still needs its concrete case, per the contract. A number from fallow is evidence,
not a finding.

Not yours: whether the design is bigger than it needs to be, speculative abstraction and reuse of
an existing helper (Simplicity), import boundaries between apps and packages, which ESLint and
Architecture own, and C# (no tool runs there yet; Simplicity reads it).
