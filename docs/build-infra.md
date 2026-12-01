# Build infrastructure — Turborepo, GitHub Actions, Azure Container Apps

How the monorepo is checked, built and released, and why it is shaped this way. Rulesets and
the Storybook project's Vercel settings live outside version control; this doc is the runbook
for onboarding, recreating them, or debugging a build that ran when it should not have.

## Overview

| Layer                    | Role                                                                 | Where configured                                          |
| ------------------------ | -------------------------------------------------------------------- | --------------------------------------------------------- |
| **Turborepo**            | Task graph, local + remote cache                                     | [`turbo.json`](../turbo.json)                             |
| **GitHub Actions**       | Path-aware quality gate on PRs; release from `staging` to prod once CI passes | [`.github/workflows/`](../.github/workflows/)           |
| **Azure Container Apps** | Host for the API and the web app (Bicep + digest promotion)          | `bicep/`, release workflows                               |
| **Vercel**               | Storybook only                                                       | Its Vercel project + `apps/storybook/vercel.json`         |

Three layers: **quality** (path-aware CI on every PR), **release** (every merge
into `staging` once its CI passes, unless [only docs changed](#continuous-deployment), through staging to prod), **infra** (`main.bicep` in each release that changes it or a file it reads, `platform.bicep` by hand).

### Branch contract

**Release model.** `staging` is pre-prod — the **only review gate**. Every PR into
`staging` needs code-owner review and green CI. No one can bypass,
admins included. `staging` is also the only release branch: `main` is retired
([retiring `main`](#retiring-main-plat-1075)) and nothing replaces it. Direct pushes to `staging` are blocked for everyone.

**Review is code-owner review, nothing more.** `staging review` requires zero
approvals beyond the code owners', so a PR waits only on the paths its author
does not own. An author cannot approve their own PR, but GitHub does not ask for
an approval on a path the author alone owns: the backend lead merges an
`apps/api/`-only PR without one, and waits for the frontend lead once the PR also
touches `apps/web/`. The `*` line in [`CODEOWNERS`](../.github/CODEOWNERS) gives
every path an owner, so a PR from someone who owns nothing needs an owner's
approval on everything it touches. That line must stay: a path with no owner
would merge with no approval at all.

**Every merge into `staging` reaches prod on its own** (PLAT-1071), unless only docs changed since
prod's release: once CI passes on the commit,
`release-staging` releases staging, runs the smoke job and promotes the same digests to prod
([continuous deployment](#continuous-deployment)). There is no other way to prod, and no hotfix
path: an urgent fix is an ordinary PR into `staging` (or a revert), and a [rollback](#rolling-back)
buys the time to review it.

`dev` follows prod. Once `release-staging` has released staging and then prod, the same run deploys the
same four digests to `dev` in the same order, so dev runs what staging and prod run. Its `dev` job is
outside the `release-staging` group, in `release-dev`, so the next merge's release never waits for dev.
A run that does not release prod skips dev: a failed smoke job or prod release, a commit that is no
longer staging's tip after smoke, or a docs-only commit. Dev then stays on the last release prod got. Nothing builds for dev and nobody releases it by hand. `release-staging` has no dispatch: only CI passing on `staging`'s tip
starts it. There is no manual build-from-any-ref path into `staging` or `prod`.

Re-run only the newest release run. A re-run keeps its commit, and the branch rule still admits it.
`release-staging` checks that its commit is still `staging`'s tip before building, before prod, and
again inside the prod release, so a whole re-run, or a re-run of the failed smoke job or of the whole
`prod` job, releases nothing to prod or dev once a newer commit is on `staging`. Nothing checks a re-run of
only its `publish`, `staging` or `dev` job, or of one failed job inside `prod` (its `newest` job has
already passed): each puts that run's images back over a newer release, and a dev job re-run alone leaves dev apart from staging. To go back on purpose, use [`rollback.yml`](#rolling-back).

GitHub enforces the same split on the deploy identities. The `prod` and `staging` environments
accept jobs from `staging` only. Any other branch's job is refused before it reaches Azure.
That includes a `deploy-infrastructure` dispatch, so run it for prod and staging from `staging`,
the branch the Actions tab offers. `dev` has no branch rule:
previews use it from any branch. The settings are under
[GitHub environments](#github-environments).

Every release deploys the web app and the Entra mail router from the same commit as the API,
after the API.

**Repository rulesets** (canonical JSON in [`.github/rulesets/`](../.github/rulesets/)):

| Ruleset | Branch | Purpose |
| ------- | ------ | ------- |
| **`staging review`** | `staging` | Code-owner review, no further approvals; approvals survive new pushes; no bypass |
| **`staging CI`** | `staging` | Six checks non-strict: `contracts-check`, `api-test`, `workspace-check`, `contracts-behind`, `repo-conventions`, `repo-title`; no force push or deletion |
| **`integration history`** | `integration/**` | No force pushes; no bypass. The only rule on integration branches — see below |

Recreate any ruleset after a settings wipe:

```bash
gh api --method POST repos/Finobo-Group-ApS/finobo-monorepo/rulesets \
  --input .github/rulesets/<name>.json
```

Update a ruleset that already exists in place, by id:

```bash
gh api repos/Finobo-Group-ApS/finobo-monorepo/rulesets --jq '.[] | [.id, .name] | @tsv'
gh api --method PUT repos/Finobo-Group-ApS/finobo-monorepo/rulesets/<id> \
  --input .github/rulesets/<name>.json
```

Apply a ruleset change that requires a new check only after the workflow defining it has merged into
`staging`. Open PRs into `staging` get the new check only after their next push or title edit.

**Integration branches** (`integration/**`, see the `stacked-pull-requests` skill)
carry one ruleset, **`integration history`**: no force pushes, for anyone. That
also blocks **Update branch → Update with rebase**. Anyone with Write access can
merge into or push to an integration branch.

That is deliberate. **Update branch** pushes a brand-new merge commit straight to
the integration branch, so review or required-CI rules there would reject it
unless people could skip them — and everyone who can push has the Write or Admin
role, so the rules would block nobody. Review and green CI are enforced where the
feature enters `staging`: the ship PR needs code-owner review and the
six `staging CI` checks, with no bypass for anyone. CI still runs on every slice
PR; code-owner review and green CI before merging a slice are team practice.

Sync `staging` into an integration branch with **Update branch → Update with merge
commit** on the ship PR, or a local `git merge origin/staging` and push. Never
squash or rebase a sync — a squash drops the second parent and the next sync
re-conflicts the same commits.

### Continuous deployment

Prod gets a commit once three things pass on it: CI, the staging release and the smoke job, unless
only docs changed since prod's release (see **A docs-only merge releases nothing** below). Nothing
else stands between a merge and customers, so a meaningful change is either behind an experiment or
approved by the PO on its [preview](#preview-deployments): the pull request template's Sign-off
section. That is a team rule, not a check.

[`release-staging.yml`](../.github/workflows/release-staging.yml) starts when `ci` completes on a push
to `staging`, or on a run of `ci` dispatched on `staging` (a `workflow_run` trigger), not on the push, so nothing deploys before CI has passed on
that commit. A job CI's path filters skipped still counts as passed. A failed or cancelled CI run
releases nothing, and a re-run CI that passes starts the release. One run then:

1. checks that the commit is still `staging`'s tip
   ([`is-staging-tip.sh`](../.github/scripts/is-staging-tip.sh)), and releases nothing if it is not.
   Then it releases nothing if only docs changed since the commit prod runs
   (see **A docs-only merge releases nothing** below);
2. calls [`release-commit.yml`](../.github/workflows/release-commit.yml), which builds the four
   images, releases staging and runs
   [the smoke job](../bicep/README.md#the-smoke-job);
3. checks the tip again, then releases prod with the digests staging ran and smoke-tested, under the
   same `<sha>` tag in the shared registry. Nothing is built or re-tagged for prod. The prod release
   checks the tip a third time itself (`release-environment`'s `staging-sha`), for a re-run of it alone;
4. only if prod was released, releases dev with the same digests, outside the `release-staging` group.

**Never an older commit after a newer one.** Two quick merges' CI runs can finish in either order. A
run whose commit is no longer the tip stops at a check: the newer commit holds it, and its own release
follows once its CI passes. If that CI fails, neither reaches staging until a fix is merged. If the
older commit already reached staging, it stays there without reaching prod until a newer commit's
release passes. To release `staging`'s tip without a new merge, run `ci` on `staging` from the
Actions tab: a dispatched `ci` that passes on the tip starts the release like a push does. On `staging` a dispatch runs every job, as if **Run every CI job regardless of path
filters** were ticked, so it can never pass by skipping them all. The next merge into `staging`
releases it too. The job that calls `release-commit` is in the `release-staging` group, so releases
never overlap. The group is on that job, not the workflow, because GitHub keeps one waiting run per
group and cancels the older one: only a run that passed the first check may wait, so a run that would
release nothing can never cancel the tip's release. The prod job also joins `release-prod`, the
group a prod rollback joins, so the two never overlap. The dev job is outside `release-staging`, in
`release-dev`, so a dev deploy that waits, behind a `deploy-infrastructure` dispatch to dev for one,
holds only the next dev deploy, never the next release. Dev still never goes back: a dev job runs only
when its run released prod, which the tip check after smoke allows only for staging's newest commit, and
release jobs finish one at a time, so dev jobs join `release-dev` in staging's order. A newer one
waiting there cancels an older one that has not started, so an older run's `dev` job showing as
cancelled is expected: a newer dev job or a dev rollback replaced it while it waited.

**A docs-only merge releases nothing.**
[`needs-release.sh`](../.github/scripts/needs-release.sh) compares the commit with the newest commit
prod deployed. If any of that commit's prod deployments did not succeed, or did not come from a
`release-staging` run that finished green, it releases; it never falls back to an older green commit.
If every changed file, and every moved file's old path, is a doc path, the run stops after its
first job and prod, staging and dev keep what they run. The next merge that changes anything else
releases both. Doc paths are `docs/`, `plans/`, `.agents/`, `.claude/`, `.cursor/`, `.codex/`, any
`AGENTS.md` or `README.md`, and other Markdown outside `apps/` and `packages/`, which no image,
template or workflow reads. Anything else releases, and so does any doubt: a prod release still
running or partly failed, a prod deployment a `deploy-infrastructure` or `rollback` dispatch made, a
change too large to compare (300 files or more) or not simply ahead, or GitHub not answering. A `ci` run dispatched on `staging` always
releases, so that is the way to force one. Staging's tip may be ahead of what prod runs while only
docs differ.

**A human merges every Dependabot update.** Every merge into `staging` reaches prod, and dev
dependencies and GitHub Actions run in the jobs that build and deploy it, so nothing auto-merges.
To keep that manageable, [`dependabot.yml`](../.github/dependabot.yml) runs npm, NuGet and Actions
monthly: one minor/patch PR per ecosystem, and majors as their own PRs, grouped by family (React,
Vite, TanStack, .NET and so on). Docker stays weekly, because no advisory covers a base image and a
Node security release reaches the web image only that way. Security updates are not scheduled:
GitHub opens them as soon as an alert has a fix, at every severity.

**GitHub runs the default branch's copy.** A `workflow_run` workflow runs as `staging` holds it, with
`github.ref` `staging` and `github.sha` staging's tip when CI finished; the tip check makes that the
commit CI checked. So a change to `release-staging.yml` takes effect once merged into `staging`, and
every environment it deploys must admit `staging`, prod included.

### Retiring `main` (PLAT-1075)

Until PLAT-1071, `main` was production: `staging` merged into it as a release, `release-prod.yml`
re-tagged the images staging ran, `hotfix/*` PRs went straight into it, and `back-merge.yml` and
`guard-main.yml` kept the two branches together. Continuous deployment makes all of that redundant:
prod runs `staging`'s tip once its smoke job passes, so a second branch could only drift from it.
The workflows, the `main` rulesets' JSON and the `prod-reads-staging` role assignments are gone from
the repository. GitHub, Vercel and Azure settings are not code, so an admin makes these changes by
hand, in this order:

1. **Before merging ship PR #984:** add `staging` to the `prod` environment's branches and keep
   `main`, which still releases prod until #984 merges. Apply
   [`prod.json`](../.github/environments/prod.json) as [GitHub environments](#github-environments)
   shows, without the step that removes rules not in the JSON. Without `staging` the first
   release's prod job is refused: staging releases, the run fails, and prod and dev are unchanged.
2. **After #984 merges and its first release reaches prod:**
   1. Run the step under [GitHub environments](#github-environments) that removes rules not in
      `prod.json`, which drops `main` from the `prod` environment. In a fresh shell, set its
      variables first: `env=prod repo=repos/Finobo-Group-ApS/finobo-monorepo`.
   2. Delete the rulesets `main merge commits only`, `main release access` and `main CI`
      (Settings → Rules → Rulesets, or `gh api --method DELETE
      repos/Finobo-Group-ApS/finobo-monorepo/rulesets/<id>` with the ids the listing under
      [branch contract](#branch-contract) prints).
   3. Make `staging` the production branch of Storybook's Vercel project, so deleting `main` does
      not stop its production deploys ([Vercel](#vercel-storybook-only)).
   4. Check that the default branch is `staging` (`gh repo view --json defaultBranchRef`), then
      delete the `main` branch.
   5. Remove prod's two read roles on staging, which `platform.bicep` no longer declares and an
      incremental deployment does not delete:

      ```bash
      prod=$(az identity show -g rg-shared-platform -n id-prod-platform-deploy --query principalId -o tsv)
      staging=$(az group show -n rg-staging-platform --query id -o tsv)
      for role in "ContainerApp Reader" "Container Apps Jobs Reader"; do
        az role assignment delete --assignee "$prod" --role "$role" --scope "$staging"
      done
      ```

### GitHub environments

`staging`, `prod` and `dev-redirects` carry a deployment branch rule (canonical JSON in
[`.github/environments/`](../.github/environments/)). `dev` has none.

| Environment | Branches that may use it | Why |
| ----------- | ------------------------ | --- |
| `prod`      | `staging`                | `release-staging` promotes prod from `staging` |
| `staging`   | `staging`                | Only a merge into `staging` deploys staging |
| `dev`       | any                      | Previews run from any branch. `release-staging` releases dev from `staging` |
| `dev-redirects` | `staging`            | Only `staging`'s code writes the redirect URIs of dev's staff registration ([`preview-callbacks`](setup/entra-tenant-setup.md#preview-callbacks-on-devs-staff-registration)), and only from this environment can a job sign in as `id-dev-platform-redirects` |

GitHub creates an environment a workflow names but that does not exist, without any rule, so
apply `dev-redirects` before `preview-callbacks.yml` reaches `staging`. Admin bypass is off on all three, so the rule holds for admins too. Each JSON file
holds the environment body and its branch rules. The body carries only
`can_admins_bypass` and `deployment_branch_policy`: this repository's GitHub plan
answers 422 to `wait_timer`, `prevent_self_review` and `reviewers`, even empty.
Apply one, for example `prod`:

```bash
env=prod
repo=repos/Finobo-Group-ApS/finobo-monorepo
jq .environment .github/environments/$env.json \
  | gh api --method PUT $repo/environments/$env --input -
jq -c '.deployment_branch_policies[]' .github/environments/$env.json \
  | while read -r policy; do
      echo "$policy" | gh api --method POST $repo/environments/$env/deployment-branch-policies --input -
    done
```

GitHub never adds a branch rule twice, so running this again is harmless. It only adds,
though: a rule already there and not in the JSON, such as a wildcard, still admits its branches.
Remove those after applying:

```bash
want=$(jq -r '.deployment_branch_policies[].name' .github/environments/$env.json)
gh api $repo/environments/$env/deployment-branch-policies --jq '.branch_policies[] | "\(.id) \(.name)"' \
  | while read -r id name; do
      grep -qxF "$name" <<< "$want" || gh api --method DELETE $repo/environments/$env/deployment-branch-policies/$id
    done
gh api $repo/environments/$env/deployment-branch-policies --jq '.branch_policies[].name'
```

### Why the release model looks like this

- **Prod runs a `staging` commit.** Prod releases only a commit that was `staging`'s tip and passed CI
  and the smoke job, so `git log staging` answers what is in production up to the last green
  release, except while a [rollback](#rolling-back) holds. There is no second branch to keep in step
  with it ([retiring `main`](#retiring-main-plat-1075)).
- **Nothing deploys from a pull request on its own.** A pull request whose Docker inputs changed
  builds its images with `push: false` as a check, and releases nothing. Open pull requests deploying to one
  shared environment would overwrite it in turn, and it would then match no branch at all.
  The `preview` label gives a pull request a [preview](#preview-deployments) in dev instead: only
  the apps it changes, named after it, which never replace dev's.
- **`/health` does not prove a deployment.** It returns a constant `ok` (`Program.cs`) and
  touches no dependency or configuration, so a revision that cannot serve one guarded route
  still answers 200. `deploy-app.yml` therefore waits until the revision running the released
  digest holds all traffic: a failed revision leaves the previous one answering on the same
  hostname. It does not curl `/health`, because GitHub runners are not on the VPN that every
  environment's API, and the dev and staging web apps, require (D191, D197). On staging,
  [the smoke job](../bicep/README.md#the-smoke-job) checks the release from inside Azure instead. To check a deployment by hand, on the VPN, call
  a guarded route such as `GET /auth/me` without a token and expect 401, and read the commit from
  the container app's `apiImageTag` tag.

### How a commit becomes a running revision

| Event | Image tag | Deploys |
| --- | --- | --- |
| pull request, any base | none: built with `push: false` as a gate | nothing |
| merge into `staging`, once CI passes on it | that commit's sha | staging, then, after the smoke job, prod and then dev with the same digests; no prod release, no dev |
| manual dispatch, `rollback.yml` | an earlier release's sha, already in the registry | that environment's API, web and router, with no migration ([rolling back](#rolling-back)) |
| push to a pull request with the `preview` label, or adding the label | `pr-<N>-<sha>` of the pull request's head, only the images it changes | that pull request's preview, in dev |
| pull request closed, or the `preview` label removed | none | removes that pull request's preview (`preview-cleanup.yml`) |

A preview uses `pr-<N>-` plus the sha, so a preview build never overwrites the bare sha tag that
staging, dev and prod run. Nothing deletes `pr-*` tags, and the deploy identities hold no
`AcrDelete` ([preview images](#preview-deployments)). **Prod never rebuilds.** `release-staging` deploys
the digests staging ran under staging's own tag, and the deployment pins each digest, so prod runs
the exact bytes staging ran. A rebuild would not, because the base image tag floats. The API and
router images are built with their tag as `SENTRY_RELEASE`, so prod reports the commit staging built
([Sentry](api/shared/telemetry/sentry/setup.md#worth-knowing)).

### Rolling back

[`rollback.yml`](../.github/workflows/rollback.yml) is the emergency lever. It puts one
environment's API, web app and Entra mail router back on the images an earlier release deployed.
Dispatch it with the environment and that release's full commit sha, the one its `release-staging`
run names. It builds nothing and does not migrate. It first resolves all three
images' `<sha>` tags, and if one is missing it stops and names it before anything changes. It also
stops unless each digest is one that app has already run, from its revision history: every deploy
identity can push to the shared registry, dev's from any branch, so a tag alone could carry bytes
the environment never ran. Then it
deploys them through `deploy-app.yml` and `deploy-entra-mail-router.yml` in the release order: the
API, then web and the router. A preview's `pr-<N>-<sha>` tags never match.

- **Who may run it** is the environment's branch rule: prod and staging from `staging`, dev from any
  branch. Pick that branch in the dispatch form. There is no bypass.
- **It never runs beside a release.** It joins the environment's release concurrency group:
  `release-prod` for prod, which `release-commit`'s prod job joins, `release-staging` for
  staging and `release-dev` for dev, which `release-staging`'s dev job joins. GitHub keeps one waiting run per
  group, so a release queued behind a waiting rollback cancels it, and the other way round. Check
  that the run you wanted ran.
- **Only the images go back.** It deploys with the Bicep of the branch it runs from, so the apps'
  settings and ingress are that branch's, not the old release's. Normally that is what the last
  release set; a Bicep change on the branch that has not released yet goes out with the rollback. Rolling back staging leaves dev alone: dispatch dev on its own if it
  needs it too.
- **The next release replaces it**, as intended, and for prod that is the next merge into `staging`
  whose CI and smoke job pass. Until then the environment no longer runs its branch's tip. The real
  fix is a revert or a fix PR into `staging`, released the normal way, which takes it to prod too.
- **The schema stays new.** The old code runs against the schema the newer releases migrated to,
  so a rollback works only if every migration since that release is compatible with it. That holds
  when migrations follow [the rule](api/reference/schema-migrations.md#a-migration-must-work-with-the-release-running-in-prod):
  add first, remove in a later release. A rollback across a release that dropped or renamed
  something the old code uses can fail. Roll back no further than the release before that removal.
- **"Has run" is not "has served".** The revision check proves each app once ran that digest, not
  that it became ready: a revision that crash-looped counts too. Pick a release you know worked. If
  web or the router then fails, the API is already back while the newer web keeps serving. Dispatch
  `rollback.yml` again with the sha the environment ran before, to put all three back together.

### Release notices in Teams

Every `release-staging` and `rollback` run ends with a `notify` job that posts one card to the Teams channel
[Platform Deployment Notifications](https://teams.microsoft.com/l/channel/19%3A2819006a6662484990b2ef1fc90b3bb3%40thread.tacv2/Platform%20Deployment%20Notifications?groupId=7a569ffb-70e2-4fc5-bb92-de6527f4d8e2&tenantId=8d9aec19-5e7b-4ea8-9ca0-f6f636b5ad14), a Posts channel, so each run is its own post and talk about it goes in its replies.
Nobody has to watch Actions to know what reached prod.

The card names the commit and the pull request that merged it, with its author, and links to the run.
It gives each stage's result: Build, Staging, Smoke, Prod and Dev for a release; Resolve, API, Web and
Router for a rollback. A run with a cancelled stage and no failure is headed as cancelled. A skipped stage
says why: an earlier job failed or was cancelled, or, for a release, a newer commit took over and its
release ships this one, or only docs changed since prod's release. Each failed job is named with its first error annotation. A release that reached
prod lists every pull request merged since the last commit prod ran successfully (from the
`prod` environment's deployments), each with its Jira issue, and opens with a one-to-three sentence summary
of them that Claude Haiku writes from their titles and *What* lines. Only those go to the Claude API, never
code; without the key, or when the call fails or is refused, the card posts without the summary. It also
shows the smoke run's contact address, `SMOKE_EMAIL` plus-addressed as
`+smoke-<run id>-<attempt>`, to look up in the HubSpot sandbox.

[`notify-teams.sh`](../.github/scripts/notify-teams.sh) reads the run's jobs from the GitHub API and
groups them into stages by job-name prefix, so a job added under a stage's caller is counted without a
change here. A run whose CI failed posts nothing: it never reached the tip check. The job has
`continue-on-error`, so a failed post never makes a release or rollback look failed; it shows as a red
`notify` job in a green run. A re-run of failed jobs re-runs `notify` too, and posts again.

**Setup.** The channel's webhook is a Teams Workflows flow from the template *Send webhook alerts to a
channel*. Its URL is the repository secret `TEAMS_DEPLOYMENTS_WEBHOOK_URL`, never in the repo: the
signature in it is the only credential. The flow runs as the account that created it, so if that account
loses the channel, posts stop and `notify` fails with the webhook's answer. The summary's Claude API key
is the repository secret `ANTHROPIC_API_KEY`. It is Mike's own key in the Claude organization and
expires on 31 December 2027; it also stops if his account goes. Either way cards keep posting, only
without the summary, and `notify` logs a warning, so replace the key before then.

### Staging's URLs

Staging serves its three apps on hostnames under `beta.finobo.dk`, each with a free managed
certificate ([custom hostnames](../bicep/README.md#custom-hostnames)):

| App | URL | Who can reach it |
| --- | --- | --- |
| web | `https://app.beta.finobo.dk` | the VPN, for developers and testers |
| API | `https://api.beta.finobo.dk` | the VPN, for developers |
| Entra mail router | `https://mail-router.beta.finobo.dk` | any caller; it checks Entra's token on every call |

Use `app.beta.finobo.dk`. The web app's `WEB_APP_URL` names it as its public origin, the one its
redirects and absolute links use. The generated hosts still answer on the VPN. Dev and previews
have no custom hostnames and keep their generated hosts.

## Workflow names

Each file is named after its workflow's `name:`, so the Actions tab and `.github/workflows/` list
the same names. The Actions tab lists a `workflow_dispatch` workflow only once its file is on
`staging`, the default branch, so a renamed one cannot be dispatched under its new name until it
merges there.

| Workflow `name:`                           | File                                                                       | Trigger                           | Purpose                                                                                    |
| ------------------------------------------ | -------------------------------------------------------------------------- | --------------------------------- | ------------------------------------------------------------------------------------------ |
| `ci`                                       | [`ci.yml`](../.github/workflows/ci.yml)                                   | `pull_request` + `push` to `staging` | Path-aware quality gate; a push to `staging` checks the merged result |
| `release-staging`                          | [`release-staging.yml`](../.github/workflows/release-staging.yml)         | `ci` passed on a push to `staging`, or dispatched on it (`workflow_run`) | Stop unless the commit is staging's tip and more than docs changed since prod's release → `release-commit` in the `release-staging` group → `release-environment` for dev in the `release-dev` group ([continuous deployment](#continuous-deployment)) → post the result to Teams ([release notices](#release-notices-in-teams)) |
| `release-commit`                           | [`release-commit.yml`](../.github/workflows/release-commit.yml)           | `workflow_call`                   | Build `finobo/api`, `finobo/migrator`, `finobo/entra-mail-router` and `finobo/web` as `<sha>` in parallel → `release-environment` for staging → `smoke-staging` → tip check again → `release-environment` for prod. All with the same four digests, which it outputs for `release-staging`'s dev job. Nothing deploys unless all four built |
| `release-environment`                      | [`release-environment.yml`](../.github/workflows/release-environment.yml) | `workflow_call`                   | One environment's release: `deploy-infrastructure`, which deploys `main.bicep` only when it or a file it reads changed since the commit `main.bicep` last deployed → migrate → deploy the API → deploy web and `deploy-entra-mail-router` in parallel. Called by `release-commit` for staging and prod, and by `release-staging` for dev, so all three release the same way. With `staging-sha` (prod from `release-commit`), its first job stops the release unless that commit is still staging's tip |
| `rollback`                                 | [`rollback.yml`](../.github/workflows/rollback.yml)                       | Dispatch: environment and an earlier release's sha | Resolve that release's `finobo/api`, `finobo/web` and `finobo/entra-mail-router` tags, stopping if one is missing → deploy the API → deploy web and the router. No build, no migration. Runs in the chosen environment and its release's concurrency group ([rolling back](#rolling-back)) → post the result to Teams |
| `preview-deploy`                           | [`preview-deploy.yml`](../.github/workflows/preview-deploy.yml)           | `pull_request` labeled, synchronize, reopened, with the `preview` label | Build and deploy what the pull request changes against `staging` as its [preview](#preview-deployments) in `dev`. Keeps one comment on the pull request. |
| `preview-cleanup`                          | [`preview-cleanup.yml`](../.github/workflows/preview-cleanup.yml)         | `pull_request_target` closed or unlabeled, dispatch | Remove that pull request's preview. Checks out only its base branch's scripts. |
| `preview-callbacks`                        | [`preview-callbacks.yml`](../.github/workflows/preview-callbacks.yml)     | `pull_request_target` labeled, unlabeled, closed or reopened, for the `preview` label; dispatch | Write the redirect URIs of dev's staff registration: dev's admin app, the local one and every open pull request with the `preview` label. As `id-dev-platform-redirects`, from `staging` only. |
| `deploy-infrastructure`                    | [`deploy-infrastructure.yml`](../.github/workflows/deploy-infrastructure.yml) | `release-environment`, or dispatch | `bicep/main.bicep` only. Never names a container image. A release deploys it only when `main.bicep`, `modules/`, `params/` or `bicepconfig.json` differ from the commit in the name of the environment's latest `infrastructure-<sha>` deployment, or when that deployment did not succeed, so a change a rollback, a cancelled or failed release, or a dev dispatch from another branch left behind goes out with the next one. Prod and staging only from `staging` ([GitHub environments](#github-environments)). |
| `publish-image`                        | reusable                                                                   | `workflow_call`                   | Build and push. Every image goes through it: `app` (`api`, `migrator`, `entra-mail-router` or `web`) picks the build context, the Dockerfile and `finobo/<app>`, in one place |
| `deploy-app`                               | reusable                                                                   | `workflow_call`                   | `app` (`api`, the default, or `web`) picks `bicep/<app>.bicep` and `finobo/<app>`. Pin by digest, read the hostnames already bound to a certificate (`.github/scripts/read-certificate-bound-hostnames.sh`, shared with `deploy-entra-mail-router`), Bicep deploy, and prove traffic. An optional `pull-request` deploys that preview instead |
| `deploy-migrations`                        | [`deploy-migrations.yml`](../.github/workflows/deploy-migrations.yml)     | `workflow_call`                   | Pin by digest, deploy `migrate.bicep`, run the job once (`.github/scripts/run-container-apps-job.sh`, shared with `smoke-staging`), fail unless the execution succeeded. An optional `pull-request` migrates that preview's database with its own job |
| `smoke-staging`                            | [`smoke-staging.yml`](../.github/workflows/smoke-staging.yml)             | `workflow_call`                   | After staging's release: deploy `smoke.bicep`, run the job once with the same script, fail unless the execution succeeded. The job checks health, booking times and a calculation, and books one real meeting ([the smoke job](../bicep/README.md#the-smoke-job)). Staging only |
| `deploy-entra-mail-router`                         | [`deploy-entra-mail-router.yml`](../.github/workflows/deploy-entra-mail-router.yml)       | `workflow_call`                   | Pin by digest, deploy `entra-mail-router.bicep`, prove traffic + health. Called by `release-environment` and `rollback`; no preview input, so a preview never gets the router |
| `mirror-test-images`                       | [`mirror-test-images.yml`](../.github/workflows/mirror-test-images.yml)   | Path on `HarnessImages.cs`        | Copy pinned Testcontainers images to GHCR (Docker Hub rate limits on hosted egress)        |

## CI job names: `{surface}-{verb}`

Every quality job in [`ci.yml`](../.github/workflows/ci.yml) uses the same convention (enforced by
`pnpm check:agent-docs`):

- **Surface** — the thing under test: `workspace` (Turbo graph), `api`, `web`,
  `contracts`, `repo`.
- **Verb** — what the job proves: `check`, `test`, `image`, `changes`.
- Job `id` and `name:` are the same string. That string is the GitHub status-check
  context.
- Never name a job after a CLI (`dotnet`, `pnpm`, `turbo`).

| Job               | Proves                                                                                                   |
| ----------------- | -------------------------------------------------------------------------------------------------------- |
| `repo-changes`    | Path router only — not a quality gate                                                                    |
| `workspace-check` | Prettier at the repo root, always; then Turbo lint, typecheck, test, and the build of web and Storybook |
| `web-test`        | Playwright journeys against the real web build, .NET API and a fresh Postgres; not a required check yet |
| `api-test`        | .NET restore, build, OpenAPI drift, whitespace and code-style check, every test project once            |
| `api-image`       | API Dockerfile, `push: false`                                                                            |
| `web-image`       | Web Dockerfile, `push: false`                                                                            |
| `contracts-check` | Regenerate, drift, breaking-change                                                                       |

`api-test` skips a full `dotnet format`: the build already runs every analyzer and enforces
most style rules. Whitespace, naming rules (IDE1006) and using order are the parts it does not
enforce, so the job checks those with `dotnet format whitespace` and `dotnet format style`.

## Path-aware CI

One `ci` workflow keeps required check names stable. A `repo-changes` job always runs
([dorny/paths-filter](https://github.com/dorny/paths-filter)); the image jobs use `if:` on its
outputs, and the three required jobs gate their own steps on them. Releases have no path list:
every merge into `staging` whose CI passes releases everything, to staging, dev and prod, unless only
docs changed since prod's release ([continuous deployment](#continuous-deployment)).

### Draft pull requests

A draft runs no CI (PLAT-1161). `ci`, `repo-title`, `contracts-behind` and `infra-what-if` skip
every job while the pull request is a draft and also trigger on `ready_for_review`, so pushes to a
draft cost nothing and marking it **Ready for review** runs the full set on its head. Run the
checks locally while it is a draft: `pnpm lint`, `pnpm typecheck` and `pnpm test`, plus the
[`dotnet` commands](../apps/api/AGENTS.md#commands) for an API change. To run CI on a draft
anyway, start it by hand: `gh workflow run ci --ref <branch>`; its checks land on the same commit.
The jobs a draft skips show as skipped and block nothing, since GitHub does not merge a draft.

About 41% of the Blacksmith spend from 1 to 25 November 2026 was CI on drafts.

### Surfaces

| Output      | Paths (summary)                                                                                                                       | Jobs that run                                         |
| ----------- | ------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------- |
| `api`       | `apps/api/**`, the API, migration and Entra mail router Bicep, their release and deploy workflow files                                 | `api-test`                                            |
| `api-image` | `apps/api/Dockerfile`, `.dockerignore`, `global.json`, `.editorconfig`, `Directory.Build.*`, `Directory.Packages.props`, `*.csproj`   | `api-image`                                           |
| `web-image` | `apps/web/Dockerfile`, root `.dockerignore`, `.npmrc`, `package.json`, lockfile, `pnpm-workspace.yaml`, `turbo.json`, web and package manifests, `apps/api/pii-redaction.json` | `web-image`                                   |
| `contracts` | `packages/api-contracts/**`, `apps/api/openapi.json`                                                                                  | `contracts-check`                                     |
| `js`        | `apps/web`, `apps/storybook`, `packages/**`, `bicep/**`, `apps/api/pii-redaction*.json`, root JS config (`package.json`, lockfile, eslint, prettier, tsconfig) | the Turbo steps of `workspace-check`                  |
| `e2e`       | `apps/web/**`, `apps/api/**`, `packages/**`, the compose file, root `package.json`, lockfile, `pnpm-workspace.yaml`, `turbo.json` | `web-test` |
| `ci`        | `.github/workflows/**`, `.github/scripts/**`                                                                                          | **everything** (pipeline edits must prove themselves) |

The image outputs list only what the Dockerfiles read beyond the native build. The API image's
realistic break is a new project missing from the Dockerfile's explicit `COPY` list; the web
image adds `turbo prune` and a pruned frozen install. A source-only change is already built by
`api-test` or `workspace-check`.

**Always run:** `repo-changes`, `workspace-check`, `api-test` and `contracts-check`.
`workspace-check` runs Prettier on every change, because Prettier is repo-wide, and its lint,
typecheck, test and build steps only when `js` or `ci` is true. A docs-only or `apps/api`-only
change still pays for one install, but the required check always reports. Do **not** use
workflow-level `paths:` on `ci.yml` — a skipped
required workflow blocks the PR.

**Skip entirely when surface is false:** `api-image`, `web-image` and `web-test`. `web-test`
is not required yet: it joins the `staging CI` ruleset after about 20 green PR runs. The required
`api-test` and `contracts-check` always run instead: a first `Relevant change?` step reads
`repo-changes` and gates every other step, so an irrelevant change passes in seconds. A job
skipped by its `if:` sometimes reports no check at all, which leaves the PR blocked on
"Expected" (PLAT-984). The three required jobs also run when `repo-changes` fails, and fail.

**On a push** to `staging`, `repo-changes` diffs against the default branch, `staging`.
A `staging` push therefore compares with `github.event.before`, the commit before the merge,
and a branch's first push lists every file. Each push has a concurrency group of its own, so a
later merge never cancels the run checking an earlier one.

**Manual override:** `workflow_dispatch` on `ci.yml` with `force-all: true` runs the
full graph. A dispatch on `staging` always does, ticked or not, because a passing one starts a
release ([continuous deployment](#continuous-deployment)).

### Example outcomes

- `apps/web` source only → every `workspace-check` step + `web-test`. No `api-image`, `web-image`; `api-test`
  and `contracts-check` report success without running their steps.
- `apps/api` source only → `workspace-check` (Prettier only) + `api-test` + `web-test`, plus
  `contracts-check` when `openapi.json` moved. `api-image` only when a project file, the
  Dockerfile or a restore input changed.
- `apps/api/pii-redaction*.json` → the same, plus every `workspace-check` step, because
  `packages/pii-redaction` reads both files, and `web-image` for `pii-redaction.json`, which the
  web image copies.
- `packages/api-contracts` → every `workspace-check` step + `contracts-check` + `web-test`. `api-test` runs
  its steps only if `openapi.json` / `apps/api` also moved, and there is no `web-image` unless its
  `package.json` changed.
- A dependency bump (lockfile) → every `workspace-check` step + `web-image` + `web-test`.
- `docs/**` only → `repo-changes` + `workspace-check` (Prettier only); `api-test` and
  `contracts-check` report success without running their steps.
- `.github/workflows/ci.yml` → everything.

Turbo lint/typecheck/test stay **full-graph on purpose** when JS workspaces change: a
contracts break must fail `apps/web` typecheck. Remote cache (`TURBO_TOKEN`) makes
unchanged packages cheap.

### Required status checks

Required checks are enforced by repository rulesets, not classic branch protection:

- **`staging CI`** — `contracts-check`, `api-test`, `workspace-check`, `contracts-behind`,
  `repo-conventions`, `repo-title` (non-strict; `contracts-behind` catches the stale branch that
  matters).

Canonical payloads: [`.github/rulesets/`](../.github/rulesets/).

**`contracts-behind`** ([`contracts-behind.yml`](../.github/workflows/contracts-behind.yml))
fails a PR into `staging` when `staging`'s `openapi.json` has a breaking change the branch
does not have: a break that merged after the branch last met `staging`. Non-strict alone lets
such a PR merge on checks that passed before the break landed. It runs the breaking-change
detector from the branch's merge base to `staging`, with no label waiver, on every push to the
PR. On every push to `staging`, `contracts-recheck` runs it again for each open PR into
`staging` and sets the same context as a commit status on its head, so a PR that was green
turns red when a break lands; **Update branch** clears it. The re-check fails closed: before
anything else it sets `contracts-behind` pending on the head of every open PR it will check, then
posts each real result on that same head. If it fails, times out or is cancelled partway, the PRs
it did not reach stay pending, so their merge is blocked until `contracts-recheck` is re-run or the
PR gets a new push. Slice PRs into an
integration branch never run it.

### Web deploy (release workflows only)

Web reaches Azure only through [`release-staging.yml`](../.github/workflows/release-staging.yml),
which also releases dev and prod, back to
an earlier release's image through [`rollback.yml`](../.github/workflows/rollback.yml), and a
preview's through [`preview-deploy.yml`](../.github/workflows/preview-deploy.yml). CI's `web-image`
job validates the [`apps/web/Dockerfile`](../apps/web/Dockerfile) build (`push: false`) when
one of its inputs changes, but does not push or deploy. Publishing and deploying need the four
GitHub Environment variables listed under
[Bicep release workflows](#bicep-release-workflows).

### Bicep release workflows

The reusable [`publish-image.yml`](../.github/workflows/publish-image.yml) and
[`deploy-app.yml`](../.github/workflows/deploy-app.yml) workflows authenticate
with OIDC via `azure/login`. Each GitHub Environment (`dev`, `staging`, `prod`) must
define these **variables** (not secrets): `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
`AZURE_SUBSCRIPTION_ID`, and `AZURE_CONTAINER_REGISTRY` (registry name only, e.g.
`crplatformfinobo` — not `*.azurecr.io`). If any are missing, publish or deploy fails
before Azure login with a preflight error naming the gap. The same check
rejects whitespace. `azure/login` trims its inputs, so a padded value logs in
and then fails in `az acr login` or an image reference. That failure does not
name the variable. These four values are GUIDs or a registry name. The workflows
read these variables only; a repository secret of the same name is never read.

`staging` also needs `SMOKE_PHONE` (E.164, `+45…`) and `SMOKE_EMAIL`: a phone and a mailbox Finobo
owns, which [the smoke job](../bicep/README.md#the-smoke-job) books a real meeting for. Without them
`smoke-staging` fails before it logs in, and so does the release.

Do not bake `API_URL`, `WEB_APP_URL`, cookie secrets, or Sentry/PostHog tokens into the
image. Set them on the Container App at runtime. Public browser values (`VITE_*`) must
be present at **image build** time if they should be inlined. The web's Sentry DSN is the
**repository** variable `VITE_SENTRY_DSN`, not an environment one, because prod runs the image
staging built and CI's `web-image` job names no environment. It is the DSN of the one Sentry
project, `finobo-platform`, that the web, the API and the router share. Without it the web builds
with Sentry off.
`VITE_SENTRY_RELEASE` is the image tag, so the web's server and browser report the release the
image was built for. Prod runs the image staging ran, by digest, rather than rebuilding it, so prod
reports the commit staging built, as the API and the router do.

### Azure what-if on pull requests

[`infra-what-if.yml`](../.github/workflows/infra-what-if.yml) runs `main.bicep`'s what-if
against dev, staging and prod on every pull request that touches `bicep/`, and writes each
result to the run summary. It logs in as `id-shared-platform-whatif`, which `platform.bicep`
declares and federates on the `pull_request` subject, so the job names no GitHub environment.
Its custom role is `*/read` plus `Microsoft.Resources/deployments/whatIf/action`, without Log
Analytics queries, shared keys or `listKeys`, on the three environment resource groups and the three migrator identities.
It reads its client id from the **repository** variable `AZURE_WHAT_IF_CLIENT_ID`, and tenant
and subscription from the repository variables of the same names as above. Until that variable
is set the job is skipped. Fork pull requests are skipped too, and GitHub gives them no OIDC
token.

## Runners: Blacksmith

Every job runs on Blacksmith's hosted runners (`blacksmith-<n>vcpu-ubuntu-2404`), not GitHub's
`ubuntu-latest`. Checkout uses `useblacksmith/checkout`, and image builds use
`useblacksmith/setup-docker-builder` + `useblacksmith/build-push-action`, whose layer cache lives
on a Blacksmith sticky disk instead of a registry or Actions cache. That build action only runs
on Blacksmith, so going back to GitHub runners means restoring `docker/setup-buildx-action`,
`docker/build-push-action` and a `cache-from`/`cache-to` pair, not just the label.

Each builder sets a `cache-key`: `ci-<Dockerfile>` in `ci.yml`, and in the publish workflows
`staging-<Dockerfile>` for staging and `preview-<Dockerfile>` for previews.
On `staging`, `ci.yml`'s `api-image` and `web-image` use `staging-<Dockerfile>` instead, because
they are what writes it. `release-commit` builds staging's images from a `workflow_run` run, which
Blacksmith never commits (below), so its builds only read the cache. CI's push and dispatch runs on
`staging` build only merged code and do commit, and a pull request keeps `ci-`. CI builds neither
the migrator nor the Entra mail router image, so those two build cold in every release, in parallel
with the API and web builds.
A job reads and writes only the disk of its own key, so previews, which build code
nobody has reviewed yet, never touch the cache staging's images are built from. Prod builds nothing.

A key is a name, not a permission. Sticky disks are shared repository-wide with last-write-wins,
and any job may ask for any key, so a branch that edits a workflow can name `staging-`. Blacksmith's
**Branch Protection** setting (Blacksmith dashboard → Settings) closes that: it commits a sticky disk only
from `push`, `schedule` and `workflow_dispatch` runs on the default branch, `staging`; every other job
hydrates from the last committed snapshot and its writes are discarded
([Blacksmith: branch protection](https://docs.blacksmith.sh/blacksmith-caching/dependencies-sticky-disks)).
A job in a reusable workflow carries its caller's event, so `release-staging`'s `workflow_run` covers
every job `release-commit` runs. So only staging's own push and dispatch runs ever write a cache.
Without that setting the split holds only for the
workflows as committed.

Blacksmith bills per vCPU-minute, so a job takes the smallest runner unless a measured run shows
the bigger one cuts billed time by about its price ratio. A required job whose change is irrelevant
picks 2 vCPU by expression. Measured on 2,797 runs (PLAT-984): 8 vCPU over 4 cost `api-test` +56%
per run for −22% time and `workspace-check` +51% for −24%.

| Runner | Jobs |
| ------ | ---- |
| 4 vCPU | `api-test`, `workspace-check` (relevant change only); `api-image`, `web-image`, `publish-image.yml` (pending a cold-cache test on 2 vCPU) |
| 2 vCPU | Everything else: `contracts-check`, the no-op `api-test` and `workspace-check`, path filters, conventions, `contracts-behind`, deploy, migrate, comment, cleanup and release-resolve jobs |

Path filtering is still the first cost cut: a web-only PR drops `api-image` and runs no step of
`api-test`.

Azure self-hosted runners are **not implemented**. They become worth revisiting when:

- ACR moves to Premium + private endpoint (runners must sit in the VNet to push).
- A deploy job must reach Key Vault or VNet-only Postgres.

See [`bicep/modules/container-registry.bicep`](../bicep/modules/container-registry.bicep)
for the explicit "Premium + VNet runner is a later decision" note.

## Vercel: Storybook only

Storybook is the one project on Vercel, with `apps/storybook` as its root directory. Its
install and build commands are in [`apps/storybook/vercel.json`](../apps/storybook/vercel.json),
which builds through Turbo (`turbo run build --filter=@finobo/storybook`). The web app and
the API are container apps deployed by the release workflows above;
`apps/web/vercel.json` turns off Git deployments for any Vercel project still pointing at
`apps/web`.

Skipping a commit that leaves Storybook's workspace graph unchanged is Vercel's
[skip unaffected projects](https://vercel.com/docs/monorepos#skipping-unaffected-projects)
setting, which lives in the project's dashboard rather than in the repository. Edits outside
the workspace graph — root configs, `docs/`, `.github/`, broad lockfile changes — count as
affecting every project.

**Recreating the project**: root directory `apps/storybook`, production branch `staging`, no
**Ignored Build Step** script, and **Skip deployment** enabled under Build and Deployment.

## Preview deployments

A pull request gets a preview in dev while it has the `preview` label. Adding the label deploys
one, every push to the pull request updates it, and removing the label, closing or merging
removes it (D195). Only a branch in this repository gets one: the run is the pull request's own
copy of `preview-deploy.yml`, with dev's deploy identity. That is an accepted risk, because dev's
identity is already open to every branch. The preview's resources go into `rg-dev-platform`
beside dev's own and are named after the pull request, `ca-dev-platform-pr<N>-api` and so on
([naming convention](../bicep/naming-convention.md)). One comment on the pull request carries
its URLs, and every later run edits it.
To call a preview's API by hand, use the **Preview** environment of the [Bruno collection](../apps/api/bruno/README.md#against-a-preview).

A preview holds only what the pull request changes against `staging`, which is what dev runs.
That assumes dev's last release went through. When a `release-staging` run fails, in its dev job or
before it, at the smoke job for one, dev is behind staging until the next green run: a web-only preview can call an endpoint dev's API
does not have yet, and a preview API on dev's `platform` can expect schema dev's database lacks.
Nothing checks this; it is an accepted risk. Get dev green again before trusting such a preview.
Against `staging`, not the pull request's base: a slice into an integration branch that changes
the API gets an API of its own, since dev's lacks the rest of the integration branch too.
[`read-preview-state.sh`](../.github/scripts/read-preview-state.sh) reads what dev holds for the
preview, and [`plan-preview.sh`](../.github/scripts/plan-preview.sh) decides from that. Each has a
`.test.sh` beside it, as does the delete script below; run them from the repository root.

| The pull request changes | The preview gets |
| --- | --- |
| no `apps/api` | a web app on dev's API |
| `apps/api`, not web, not the contract | an API of its own on dev's `platform` database, and no web app. Test it by calling the API |
| `apps/api`, and web or the contract | an API of its own on dev's `platform`, and a web app on that API |
| a `Migrator/Sql` that differs from staging's tip | the same, on a database of its own, `platform_pr<N>` |

Web means `apps/web`, `packages` (the generated client included) and the workspace files the web
image is built from. The schema is compared with staging's tip rather than the merge base, so a
branch behind a staging migration gets a database of its own too. An API of its own is rebuilt
only when `apps/api` or `bicep` changed since the commit it runs, or its newest revision never
became ready. The database is kept between
pushes, and is deleted and migrated again only when the schema changed since its last migration,
or that migration did not succeed.
Web is rebuilt on every push that has one.

```mermaid
flowchart LR
    Plan["repo-plan<br/>what changed, what dev holds<br/>a sixth API refused"] --> Images["api-publish · api-publish-migrator · web-publish<br/>only what this push needs, tagged pr-N-sha"]
    Images --> Reset["api-reset-database<br/>schema changed since its migration"]
    Reset --> Migrate["api-migrate<br/>own database only"]
    Migrate --> Api["api-deploy"] --> WebApp["web-deploy"]
    Plan --> Behind["web-behind<br/>web-only: behind a breaking API change?"] --> WebApp
    WebApp --> Prune["repo-prune<br/>what this push no longer has"]
    Prune -.-> Comment["repo-comment<br/>also on failure"]
```

Every job after the builds runs only when nothing before it failed, so a failed build leaves the
running preview as it was. `api-reset-database` deletes the preview API before `platform_pr<N>`
([why the API goes first](../bicep/README.md#preview-databases)), and `migrate.bicep` creates the
database again. The deploys are `deploy-migrations.yml` and `deploy-app.yml` (once per app) with
`pull-request` set. `own-database` and `own-api` choose the database and the API, and the templates
refuse a pull request number for any environment but dev. `repo-prune` deletes what an earlier
push deployed and this one no longer has, after the deploys stop pointing at it. That is the API,
job, database and queue when the pull request no longer changes `apps/api`, the job and database
when the schema is back in line with staging's, and the web app when the pull request no longer
changes web.

Previews with an API of their own are limited to five, because each API holds up to three of
dev's server's connections ([the budget](api/reference/data-layer.md#where-the-pool-ceiling-comes-from)).
`repo-plan` refuses a sixth before it builds, and names the five. It counts the
`ca-dev-platform-pr<N>-api` apps, so a half-removed preview counts too. A web-only preview holds no
connection and does not count. Roles are server-wide in Postgres, so a pull request that changes
the role scripts changes them for all of dev's server when its own database migrates.

A preview API on dev's `platform` writes test data that dev's web app and every web-only preview
show. That is accepted: if that data can break web, web has a bug worth finding. When staging
migrates dev's database, an API-only preview behind that migration can fail until its next push.
The push then finds the branch's schema behind staging's, and gives it a database of its own.

A web-only preview runs on dev's API, which runs staging. When staging has a breaking API change
the branch lacks, `web-behind` stops the deploy with
[`contracts-behind.sh`](../.github/scripts/contracts-behind.sh). That is the check that blocks the
merge, and it has no waiver here either. The last good preview stays up. The comment opens with a
**Blocked** notice that lists the commits which changed the spec since the branch left staging, and
names the fix: **Update branch**. A preview with an API of its own runs web on that API, so this
check does not apply to it.

Preview builds are cold. Blacksmith commits a sticky disk only from the default branch
(`staging`), so a `pull_request` run reads the `preview-` cache but never saves it, and the cache
warms only from runs on `staging`. The plan's estimate of about 2.5 minutes for a web-only push
used build times measured with a warm cache, so a real push takes longer. How much longer has not
been measured yet.

A preview is behind the same VPN allowlist as dev, so open its URLs and call its API on the VPN.
A preview runs as `Development`, like dev, with dev's Entra tenant, vault, server and external
accounts (inMobile, RådtilBolig, Resend). It scales between zero and one replica and reports to
Sentry as `development`. The API skips a `ConnectionStrings--Platform` in the vault, so a preview
connects to its own database even while dev's vault holds a copy. A preview built from a branch
older than that skip reads dev's `platform` until the copy is gone ([one home per key](../bicep/README.md#non-secret-app-config-is-in-apibicep-not-here-and-not-in-an-appsettings-file)).
An API of its own has its own upload and meeting invitation queues. A preview has no
Entra mail router.

`preview-cleanup` removes the preview when the pull request closes, merged or not and conflicted
or not, or loses the `preview` label. It can also be dispatched with a number. It checks out only
its base branch's scripts, so nothing from the pull request runs with dev's identity. Other
labels, and a close without the `preview` label, start no runner. A pull request with the label
but no preview comment ends without logging in to Azure. If the comment is missing because the
comment job failed or someone deleted it, the preview stays. It keeps its slot in the limit and
needs `preview-cleanup` dispatched by hand. Otherwise the run deletes the web app, the API, the
job, the database and the two queues, in that order, with
[`delete-preview-resources.sh`](../.github/scripts/delete-preview-resources.sh). It treats "not
found" as done and marks the comment removed. Every name it builds carries `pr<N>`, from a number
it checks first, so it cannot reach dev's own apps or `platform`. Nothing sweeps orphans: a
preview whose removal failed stays until someone dispatches `preview-cleanup` for it.

Its images stay in the registry for now. Untagging alone would free no space, because the Standard
registry keeps untagged manifests, so a cleanup that deletes the images comes back when registry
storage becomes a real cost.

Both workflows use the concurrency group `preview-<N>`, so a deploy and a removal of one preview
never run at the same time. Only a run that deploys or removes joins it, so another label's change,
or closing a pull request that has already lost the label, never cancels one waiting there. A
deploy reads the pull request again before it starts, so re-running an old run after the label is
gone deploys nothing. GitHub keeps only one pending run per group, and a newer run cancels
the one waiting. A removal queued behind a running deploy therefore replaces any push queued
before it, and a push after the label is gone starts nothing.

`preview-callbacks` keeps one callback per open pull request with the `preview` label on dev's staff
registration, for the preview API's staff sign-in. It runs from `staging` only, as an identity no
preview can use ([preview callbacks](setup/entra-tenant-setup.md#preview-callbacks-on-devs-staff-registration)).

## Workspace graph

Vercel skip-unaffected and Turbo `--filter` both depend on explicit `workspace:*`
entries in each app's `package.json`.

```
@finobo/tokens
  ├── @finobo/ui          → web, storybook
  └── @finobo/brand       → web, storybook (sync-brand before build)

@finobo/api-contracts     → web
@finobo/i18n              → web (Paraglide compile; must be a declared dependency)
```

When adding a new cross-package dependency, always add it to `package.json` — do not
rely on filesystem paths in scripts alone.

## Turbo task graph

Defined in [`turbo.json`](../turbo.json):

| Task                | Depends on                                  | Notes                                |
| ------------------- | ------------------------------------------- | ------------------------------------ |
| `build`             | `^build`, `paraglide:compile`, `sync-brand` | Apps without a script skip that task |
| `typecheck`         | `^build`, `paraglide:compile`               |                                      |
| `test`              | `^build`, `paraglide:compile`               |                                      |
| `sync-brand`        | `^build`                                    | `@finobo/brand` only; not cached     |
| `paraglide:compile` | —                                           | `@finobo/web` only                   |

The backend is outside the Turbo graph and built by `dotnet`: `api-test` in
[`ci.yml`](../.github/workflows/ci.yml) runs `dotnet build` (warnings are errors) and the test
suites. `contracts-check` has no .NET step at all — it regenerates the TypeScript contracts
from the committed `openapi.json` and gates the generated-drift diff and breaking-change check.

## Verification

After changing dashboard settings or this repo's build config:

1. **Web-only PR** — edit `apps/web/src/**` only. Expect `repo-changes` to report `js`;
   `api-image` and `web-image` skipped; `api-test` and `contracts-check` green with every step
   but `Relevant change?` skipped; every `workspace-check` step ran.
2. **Docs-only commit** — expect `workspace-check` as success with only its Prettier step run
   (the Turbo steps show as skipped).
3. **Runners** — every `runs-on:` names the Blacksmith label, and every `useblacksmith/*` step is
   pinned to a commit SHA; no Azure runner resources.
4. **Node from `.nvmrc`** — every `setup-node` uses `node-version-file: .nvmrc`. `useblacksmith/checkout`
   and `dorny/paths-filter` in `ci.yml` run on Node 24 action runtimes
   (checkout v1.8.2, paths-filter v4).
5. **App-only change** — e.g. edit `apps/web/**` only. Vercel **storybook** skips
   unless its graph changed. Web ships via ACA release workflows, not Vercel.
6. **Schema PR** — add a script under
   `apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/`. Expect `api-test` to replay it
   from empty in the harness, and a database of its own in the pull request's preview once it
   has the `preview` label.

Local dry-run:

```bash
pnpm install
pnpm turbo run build --filter=@finobo/web --dry-run
```

## Related docs

- [Person and account deletion](./person-auth-deletion.md)
- [Shared brand assets ADR](./adr/ADR-shared-assets.md)
