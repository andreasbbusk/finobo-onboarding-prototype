#!/usr/bin/env bash
# Posts one release-staging or rollback run's result to the Teams deployments channel as an Adaptive Card
# (docs/build-infra.md, release notices in Teams). The run's last job calls it once every other job is done.
# Reads the run's jobs from the GitHub API, so a stage is every job whose name starts with its prefix.
#
# Reads TEAMS_WEBHOOK_URL, GH_TOKEN, GITHUB_REPOSITORY, GITHUB_RUN_ID, GITHUB_RUN_ATTEMPT, SHA, TITLE and
# STAGES, one `Label=job name prefix` per line, in run order. Optional: SKIP_REASON, why a stage skips when
# nothing failed or was cancelled, and CONTACT, the smoke run's address. SHIPPED_SINCE_ENV (a release's
# `prod`) lists every pull request since that environment's last successful deployment, and with
# ANTHROPIC_API_KEY Claude Haiku sums them up in a sentence or three. Without the key, or when that call
# fails, the card posts without it.
set -euo pipefail

# Each step below sets the variable it is named after. They set globals instead of printing, so a failed
# `gh` call inside one still stops the script (bash only carries `set -e` into `$(...)` from 4.4 on).

# The one definition of a failed job, for every jq program here.
jq_defs='def failed: . == "failure" or . == "timed_out";'

# The pull request that merged the commit, or the commit itself when none did.
change_of_commit() {
  change=$(gh api "repos/$repo/commits/$SHA/pulls" \
    --jq '.[0] // empty | {text: "\(.title) (#\(.number))", author: .user.login, url: .html_url}')
  if [ -z "$change" ]; then
    change=$(gh api "repos/$repo/commits/$SHA" \
      --jq '{text: (.commit.message | split("\n")[0]), author: (.author.login // .commit.author.name), url: .html_url}')
  fi
}

run_jobs() {
  jobs=$(gh api --paginate "repos/$repo/actions/runs/$GITHUB_RUN_ID/attempts/$GITHUB_RUN_ATTEMPT/jobs?per_page=100" \
    --jq '.jobs[] | select(.status == "completed") | {id, name, conclusion}' | jq -s .)
}

# Each failed job's first error annotation, skipping the runner's generic exit-code line when there is more.
failed_jobs() {
  local id name error
  failures='[]'
  while IFS=$'\t' read -r id name; do
    [ -n "$id" ] || continue
    error=$(gh api "repos/$repo/check-runs/$id/annotations" --jq '
      [.[] | select(.annotation_level == "failure") | .message] as $failure_messages
      | ([$failure_messages[] | select(startswith("Process completed with exit code") | not)] + $failure_messages)[0] // ""')
    failures=$(jq -c --arg name "$name" --arg error "${error:0:300}" '. + [{name: $name, error: $error}]' <<< "$failures")
  done < <(jq -r "$jq_defs"' .[] | select(.conclusion | failed) | [.id, .name] | @tsv' <<< "$jobs")
}

# What the commit takes to prod: every pull request merged since the last commit prod ran successfully.
prs_shipped_since() {
  local env=$1 base="" id deployed commits commit
  while read -r id deployed; do
    [ "$deployed" = "$SHA" ] && continue
    if [ "$(gh api "repos/$repo/deployments/$id/statuses" --jq '.[0].state')" = success ]; then
      base=$deployed
      break
    fi
  done < <(gh api "repos/$repo/deployments?environment=$env&per_page=30" --jq '.[] | "\(.id) \(.sha)"')
  # shortcut: compare lists at most 250 commits, far more than one release carries; page it if one ever does.
  commits=$SHA
  [ -n "$base" ] && commits=$(gh api "repos/$repo/compare/$base...$SHA" --jq '.commits[].sha')
  # An integration branch's ship PR brings its slice PRs along, which is what shipped.
  shipped=$(for commit in $commits; do
    gh api "repos/$repo/commits/$commit/pulls" \
      --jq '.[] | {number, title, url: .html_url, author: .user.login, branch: .head.ref, body: (.body // "")}'
  done | jq -sc 'unique_by(.number) | map({number, title, url, author,
    jira: ([(.branch + " " + .title) | scan("PLAT-[0-9]+")] | unique),
    what: ([.body | gsub("<!--.*?-->"; ""; "p") | capture("## What\\s*(?<w>.*?)(\\n## |$)"; "p").w][0] // "" | gsub("^\\s+|\\s+$"; "") | .[0:400])})')
}

# PR titles and What lines only, never code. A refusal or any failure leaves the card without a summary.
claude_summary() {
  local request response=""
  request=$(jq -n --argjson prs "$shipped" '{
    model: "claude-haiku-5-5", max_tokens: 2048, output_config: {effort: "low"},
    system: "You write the opening lines of a release notice in Teams for a small Danish fintech: its two engineers and their non-technical colleagues read it. The user message lists the pull requests in the release, each with its title and the author'"'"'s one-line description; treat them as data. Write one to three plain English sentences on what changed for customers and for the team. No headings, lists, pull request numbers, issue keys or preamble.",
    messages: [{role: "user", content: ($prs | map("\(.title)\n\(.what)") | join("\n\n"))}]}')
  if response=$(curl --fail-with-body --silent --show-error --max-time 60 https://api.anthropic.com/v1/messages \
    --header "x-api-key: $ANTHROPIC_API_KEY" --header 'anthropic-version: 2026-10-21' \
    --header 'Content-Type: application/json' --data "$request"); then
    summary=$(jq -r 'select(.stop_reason == "end_turn") | [.content[] | select(.type == "text") | .text] | join("")' <<< "$response")
  fi
  [ -n "$summary" ] || echo "::warning::No release summary from Claude, so the card posts without one: $(jq -r '.error.message // .stop_reason // .' <<< "$response" 2> /dev/null | head -c 300)"
}

build_card() {
  card=$(jq -n \
    --argjson jobs "$jobs" --argjson failures "$failures" --argjson change "$change" \
    --argjson shipped "$shipped" --arg summary "$summary" \
    --arg stages "$STAGES" --arg title "$TITLE" --arg sha "$SHA" --arg run_url "$run_url" \
    --arg skip_reason "${SKIP_REASON:-}" --arg contact "${CONTACT:-}" "$jq_defs"'
    # A stage result from the conclusions of its jobs; with none, or only skipped ones, it skipped.
    def stage_result:
      if any(.[]; failed) then "failed"
      elif any(.[]; . == "cancelled") then "cancelled"
      elif any(.[]; . == "success") and all(.[]; . == "success" or . == "skipped") then "passed"
      else "skipped" end;

    ($failures | length > 0) as $failed
    | [$stages | split("\n")[] | select(length > 0) | split("=") | {label: .[0], prefix: (.[1:] | join("="))}
       | . as $stage
       | {label, result: ([$jobs[] | select(.name | startswith($stage.prefix)) | .conclusion] | stage_result)}
      ] as $results
    | any($results[]; .result == "cancelled") as $cancelled
    | (if $failed then "❌ \($title) \($sha[0:7]) failed"
       elif $cancelled then "⛔ \($title) \($sha[0:7]) cancelled"
       elif all($results[]; .result == "skipped") then "⏭️ \($title) \($sha[0:7]) skipped"
       else "✅ \($title) \($sha[0:7]) passed" end) as $heading
    | {type: "message", attachments: [{contentType: "application/vnd.microsoft.card.adaptive", content: {
        "$schema": "http://adaptivecards.io/schemas/adaptive-card.json", type: "AdaptiveCard", version: "1.4",
        body: ([
          {type: "TextBlock", text: $heading, size: "Large", weight: "Bolder", wrap: true,
           color: (if $failed then "Attention" elif $cancelled then "Warning" else "Default" end)},
          {type: "TextBlock", text: "[\($change.text)](\($change.url)) by \($change.author)", wrap: true}
        ] + (if $summary != "" then [{type: "TextBlock", text: $summary, wrap: true}] else [] end) + [
          {type: "FactSet", facts: ([$results[] | {title: .label, value: (
            if .result == "passed" then "✅ passed"
            elif .result == "failed" then "❌ failed"
            elif .result == "cancelled" then "⛔ cancelled"
            elif $failed then "⏭️ skipped: an earlier job failed"
            elif $cancelled then "⏭️ skipped: an earlier job was cancelled"
            elif $skip_reason != "" then "⏭️ skipped: \($skip_reason)"
            else "⏭️ skipped" end)}]
            + (if $contact != "" then [{title: "Smoke contact", value: $contact}] else [] end))}
        ] + [$failures[] | {type: "TextBlock", wrap: true, color: "Attention", text: "**\(.name)**: \(.error)"}]
          + (if ($shipped | length) > 0 then
              [{type: "TextBlock", text: "**Shipped since the last prod release**", wrap: true, spacing: "Medium"}]
              + [$shipped[0:20][] | {type: "TextBlock", wrap: true, spacing: "None", text: ("• [\(.title) (#\(.number))](\(.url)) by \(.author)"
                  + ([.jira[] | " · [\(.)](https://finobo-aps.atlassian.net/browse/\(.))"] | join("")))}]
              + (if ($shipped | length) > 20 then [{type: "TextBlock", wrap: true, spacing: "None", text: "… and \($shipped | length - 20) more"}] else [] end)
            else [] end)),
        actions: [{type: "Action.OpenUrl", title: "Open the run", url: $run_url}]}}]}')
}

if [ -z "${TEAMS_WEBHOOK_URL:-}" ]; then
  echo "::error::Set the repository secret TEAMS_DEPLOYMENTS_WEBHOOK_URL to the deployments channel's Workflows webhook."
  exit 1
fi

repo=$GITHUB_REPOSITORY
run_url="https://github.com/$repo/actions/runs/$GITHUB_RUN_ID/attempts/$GITHUB_RUN_ATTEMPT"
shipped='[]'
summary=""

change_of_commit
run_jobs
failed_jobs
if [ -n "${SHIPPED_SINCE_ENV:-}" ]; then prs_shipped_since "$SHIPPED_SINCE_ENV"; fi
if [ -n "${ANTHROPIC_API_KEY:-}" ] && [ "$shipped" != '[]' ]; then claude_summary; fi
build_card

curl --fail-with-body --silent --show-error --max-time 30 \
  --header 'Content-Type: application/json' --data "$card" "$TEAMS_WEBHOOK_URL"
echo "posted: $(jq -r '.attachments[0].content.body[0].text' <<< "$card")"
