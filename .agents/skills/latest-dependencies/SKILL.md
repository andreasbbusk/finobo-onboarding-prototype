---
name: latest-dependencies
description: Look up the latest version in the official registry instead of recalling one. Use before adding or upgrading a package, scaffolding a project, or choosing a runtime or SDK version.
---

# latest-dependencies — never ship a stale version

## When to use

- TRIGGER when: about to run `dotnet new`, `dotnet add package`, `npm install <pkg>`, `npm create`, `pnpm add`, `yarn add`, `pip install`, `poetry add`, `uv add`, `uv init`; about to edit `Directory.Packages.props`, `*.csproj`, `package.json`, `requirements.txt`, `pyproject.toml`, `Pipfile`; about to choose a `<TargetFramework>`, `engines.node`, or `python_requires`; the user says "add package X", "install Y", "create a new project", "use library Z", "upgrade dep".
- SKIP: editing `package-lock.json`, `yarn.lock`, `pnpm-lock.yaml`, `packages.lock.json`, `poetry.lock`, `uv.lock`, `requirements.txt` *with hashes pinned by tooling* — those are generated. Skip if the user has explicitly said "pin to exactly version X" or "stay on the old major for compat reasons".

The default failure mode this skill exists to prevent: writing `<PackageVersion Include="Microsoft.EntityFrameworkCore" Version="9.0.0" />` because that's what a year-old training corpus remembered, when nuget.org has 10.0.x available *today*. Versions move every week; training data does not. Look it up.

## 1. The core rule

Before any dependency lands in a file, **fetch the current latest version from the official registry**. Never copy a version number from memory, an old README, an issue thread, or a different file in the repo. Those go stale; the registry is the source of truth.

- **Libraries / packages** → latest **stable** version (skip pre-releases: `-preview`, `-rc`, `-beta`, `-alpha`, `-next`, `-canary`).
- **Runtimes / SDKs / language versions** → latest **LTS** where the ecosystem publishes an LTS train; otherwise latest stable.
- **Never pin to a `.0` major.minor.** `10.0.0` skips a year of security patches that `10.0.x` already includes. Use the highest stable patch published.

If the network is unavailable or the registry can't be reached, follow the **fallback ladder** in §6 — do not guess from training data and do not silently fall back to whatever you remember. Guessing is the exact failure mode this skill exists to prevent.

## 2. Major-version bumps need a heads-up

"Latest" doesn't override semver gates. If the latest stable is a new major that introduces breaking changes versus what the project (or the user's ask) currently uses — e.g. `ApplicationInsights 2.x → 3.x`, `FluentAssertions 7 → 8`, `React 18 → 19` — surface the bump to the user before applying:

> "Latest stable of FluentAssertions is `8.6.0`, but the repo is on `7.x`. v8 has breaking changes in its assertion API. Bump to v8 (and migrate) or pin the latest `7.x` patch?"

Within the same major, just take the highest patch.

## 3. .NET / NuGet

### Target framework

- Use the **latest LTS TFM**. .NET's even-numbered releases are LTS (3 yrs support); odd-numbered are STS (18 mo).
- Confirm the current LTS at https://dotnet.microsoft.com/platform/support/policy/dotnet-core before scaffolding — don't hardcode a TFM you remember.
- `dotnet new <template>` defaults to whatever SDK is installed; verify it matches the LTS you want. Override with `--framework net<N>.0` if needed.

### NuGet package version

Query the flat-container index (fast, public, no auth):

```bash
curl -s https://api.nuget.org/v3-flatcontainer/<package-id-lowercase>/index.json \
  | jq -r '.versions[]' | grep -vE '-(preview|rc|beta|alpha)' | tail -1
```

PowerShell equivalent:

```powershell
(Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/<id-lowercase>/index.json").versions `
  | Where-Object { $_ -notmatch '-' } | Select-Object -Last 1
```

- Package IDs are case-sensitive in the URL — lowercase them.
- For Central Package Management (`Directory.Packages.props`), pin the exact patch in `<PackageVersion Version="…" />`.
- For loose `<PackageReference Version="…">` projects, also pin the exact patch by default.

### Package families align

EF Core, ApplicationInsights, Serilog, Azure SDK, Microsoft.Extensions.\*, OpenTelemetry — these ship a family of subpackages on the same release train. Align them on **the same patch**:

> Don't add `Microsoft.EntityFrameworkCore` at `10.0.8` and `Microsoft.EntityFrameworkCore.SqlServer` at `10.0.6`. Pick the highest patch all family members publish.

## 4. Node.js / npm

### Node runtime version

- Use the **current Active LTS** major. Node.js promotes one even-numbered major to Active LTS each October; the previous one transitions to Maintenance LTS.
- Check https://nodejs.org/en/about/previous-releases for which line is Active LTS today.
- In `package.json`:
  ```json
  "engines": { "node": ">=<active-lts-major>" }
  ```

### npm package version

```bash
npm view <package-name> version           # latest dist-tag
npm view <package-name> dist-tags         # see latest/next/beta
npm view <package-name> versions --json   # full list (for filtering)
```

- The `latest` dist-tag is already filtered to stable — trust it unless the package's release pattern is unusual.
- In `package.json`, the conventional range is `^x.y.z` (caret = compatible minor/patch). Pin exact (`x.y.z`) only when the user asks or the package is known to break on minor bumps.
- Apply the same rule to `pnpm` and `yarn`; the registry data is identical.

### Scaffolding

`npm create vite@latest`, `npm create next-app@latest`, etc. resolve to the latest of the *creator* — but the templates they emit may still bake in older runtime/library pins. After scaffolding, audit the generated `package.json` against §4 before declaring the project done.

## 5. Python (pip / poetry / uv)

### Python version

- Use the **latest stable minor**. CPython releases a new minor each October; older minors get security fixes for ~5 years but new projects should sit on the newest.
- Check https://devguide.python.org/versions/ for the current "in development" / "stable" / "security" status.
- In `pyproject.toml`:
  ```toml
  [project]
  requires-python = ">=<latest-stable-minor>"
  ```

### Package version

```bash
# PyPI JSON API — fast, public:
curl -s https://pypi.org/pypi/<package>/json | jq -r '.info.version'

# Or via the tool itself:
pip index versions <package>          # newer pip
uv pip index versions <package>       # uv
```

- PyPI's `.info.version` is the latest **stable** by default — pre-releases are tagged separately.
- For `pyproject.toml` / `requirements.txt`, the conventional range is `~=x.y.z` (compatible release) or `>=x.y.z,<next-major`. Pin exact only when asked.
- `poetry add <pkg>` and `uv add <pkg>` resolve to latest by default — usually fine, but verify the pin they wrote into `pyproject.toml`.

## 6. When the registry is unreachable (sandbox / offline / firewall)

Sandboxes and corporate firewalls sometimes block outbound HTTP to `api.nuget.org`, `registry.npmjs.org`, or `pypi.org`. The default failure mode is to silently fall back to training-data versions, which is exactly what this skill exists to prevent. Walk this ladder instead, in order, and **stop at the first rung that works**:

1. **Try a second transport.** If `curl` is blocked, try PowerShell `Invoke-RestMethod`. If both shell transports fail, try `WebFetch`. They sometimes route differently in sandboxed environments.

2. **Try the language-native CLI.** `npm view <pkg> version`, `pip index versions <pkg>`, `dotnet list package` may succeed where raw HTTP doesn't because they go through a proxy the harness pre-authorizes.

3. **Fall back to existing pins in *this* repo, with eyes open.** Search the repo for the most recently modified `Directory.Packages.props`, `package.json`, `requirements.txt`, or `pyproject.toml` that already pins the package. A pin a teammate added last week is much better evidence of "current latest" than a version you remember from training. But it is *not* authoritative — the repo's pin may itself be stale, and you have no way to tell.

4. **Stop and ask the user.** If steps 1–3 yield nothing — no pin in the repo, no working transport — do not invent a version. Tell the user the live lookup failed and ask: "What version do you want me to use?"

**Whenever you use a fallback (rungs 2–4), say so explicitly in your reply.** Example phrasings:

> "I couldn't reach nuget.org from the sandbox. Falling back to the EF Core pin already in this solution's `Directory.Packages.props` (`10.0.6`). Please verify that's still the latest before you ship."

> "Live registry lookup was blocked and the repo has no existing pin for Zod. Stopping here — what version should I use?"

The point is: the user must know they're getting a fallback, not a verified-current version. Silent fallback is the exact failure mode that motivated this skill.

## 7. Pre-finalize checklist

Run this before reporting "added package X" / "created project Y" / "upgraded dependency Z":

- [ ] Looked up the version from the **official registry** (nuget.org, npmjs.com, pypi.org) — not from training data, not from another file in the repo, not from an old issue.
- [ ] Selected the highest **stable** version (no `-preview`, `-rc`, `-beta`, `-alpha`).
- [ ] For runtimes/SDKs: the **latest LTS** (.NET LTS TFM, Node Active LTS, latest stable Python minor).
- [ ] No `.0` pins on a freshly added major.minor (`10.0.0` is a smell — use `10.0.<latest-patch>`).
- [ ] Package families (EF Core, Azure SDK, Serilog, OpenTelemetry, Microsoft.Extensions.\*) aligned on the same patch.
- [ ] If the latest stable is a **new major** vs. what the project uses, the bump was flagged to the user before applying.
- [ ] If the registry was unreachable: walked the §6 fallback ladder and **told the user** explicitly which rung you ended on (second transport, repo pin, or asked them). No silent fall-back to training-data versions.

If any item fails, fix it before declaring the task done.

## 8. Why this matters

Out-of-date dependencies are how supply-chain CVEs land in shipped code. Latest stable patches are free fixes — the maintainer has already done the security work; pinning to `.0` reverts a year of it. LTS for runtimes is the inverse trade-off: longest tail of fixes without breaking-change churn, so you don't have to migrate yearly to dodge end-of-support windows.

The reason this skill exists in the first place: language models tend to anchor on versions they saw most often in training, and those versions are months-to-years stale on the day the model ships. The registry is one HTTP call away. Make it.
