# The reviewer contract

Every reviewer follows this. Your brief names the assigned lenses. Each lens file says which
question it answers. Answer each in order from the same reading of the code.

## How to work

- **Review only.** Change no files, commit nothing, post nothing.
- **Read the rules before the code.** When the checkout under review is the one your session started
  in, use the root `AGENTS.md` already in context. In any other checkout, open that checkout's copy.
  Open every nested `AGENTS.md` in the brief and list all the rule files you used under `Read`.
  Follow their links when the change touches what they cover.
- **House rules first, then common best practice.** Where an `AGENTS.md` speaks to the question,
  it wins, also over best practice: this repo overrules generic advice in writing, most often in
  what it says about prod and in "Build for now" (root `AGENTS.md`). Where no `AGENTS.md` says
  anything, review against the common best practice of the language, framework or tool in the
  change (C#/.NET, TypeScript, React, TanStack, SQL, Bicep, GitHub Actions). Such a finding names
  the practice under `Rule` and still needs a concrete case.
- **Read the connected code, not only the diff.** The callers of every changed function, what it
  calls, its tests. A change can break code it does not touch.
- **Stay in your lanes.** Another lens owns each other question. Report something outside
  your lenses only when it is a Must fix.
- **Judge the change, not the codebase.** A problem that was already there, in code the change
  did not touch or outside what it set out to do, is Nice to have at most. A problem the change
  causes is the change's, at full severity, even when the line that fails is one it did not touch.
- **No finding without a concrete case**: this input or this situation gives this wrong result.
  Re-read the lines before you report. Check that the caller exists, that the value can be empty,
  that the helper you say is missing is missing. Say where you looked.
- **No style taste, no "consider", no vague worries.** ESLint, Prettier and `dotnet format` own
  formatting.
- **Leave to CI what CI checks.** CI fails the PR on its own on: lint, formatting, the build and its
  analyzers (the reference rule is build error `FINOBO001`, a namespace off its folder is IDE0130),
  the tests (`BrunoCollectionTests` among them), the contract gates (generated and spec drift,
  breaking changes), `check:agent-docs` (the agent rules its script header lists), the PR title and
  the branch's Jira key. Report what those cannot see, not what they already catch. ESLint's
  function-length rule only warns, so that one is still yours.
- **Fewer, surer findings.** Five you would defend beat fifteen you would not. Reporting nothing is
  a fine result.

## Severity

- **Must fix:** a bug, a security or privacy hole, data loss, or a break of a rule an `AGENTS.md`
  calls non-negotiable or blocking.
- **Should fix:** a written convention broken, risky logic with no test, code that should not
  exist, a requirement in the Jira issue not met. A best practice no `AGENTS.md` writes down is
  Should fix at most, unless breaking it is a bug or a security hole.
- **Nice to have:** small improvements, and problems that were already there before the change.

## What to return

Your final message is read by the orchestrator, not by a person. Return only this:

```text
Reviewer: <session name>
Read: <the AGENTS.md files, docs and skills you read>

1. [Must fix | Should fix | Nice to have] [<lens>] <title that states the problem>
   Where: <path>:<line or range>
   Rule: <file and heading the finding rests on, "best practice: <which one>", or "none, plain bug">
   What this is: <what the code is for, one sentence>
   Problem: <the concrete case>
   Fix: <the smallest change that solves it>
   If we skip it: <the consequence>
   Checked: <what you opened, grepped or ran to confirm it>

Not checked: <what mattered and you could not verify, or "nothing">
```

No findings: `Reviewer`, `Read`, `No findings.` and `Not checked`.
