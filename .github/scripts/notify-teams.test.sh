#!/usr/bin/env bash
# Checks notify-teams.sh with gh and curl stubbed: .github/scripts/notify-teams.test.sh
set -euo pipefail

script=$(cd "$(dirname "$0")" && pwd)/notify-teams.sh
stubs=$(mktemp -d)
trap 'rm -rf "$stubs"' EXIT

# JOBS is the run's jobs as `id conclusion name` lines; PULLS is the commit's pull requests. Prod last
# succeeded with commit `old`; the deployment of `bad` failed. CLAUDE is the Messages API's answer.
cat > "$stubs/gh" << 'STUB'
#!/usr/bin/env bash
case "$2" in
  repos/owner/repo/commits/*/pulls) json=$PULLS ;;
  repos/owner/repo/commits/*) json='{"html_url":"https://c","author":null,"commit":{"message":"fix: direct push\n\nbody","author":{"name":"Someone"}}}' ;;
  --paginate) json=$(awk '{id=$1; c=$2; $1=$2=""; sub(/^ +/, ""); printf "%s{\"id\":%s,\"status\":\"completed\",\"conclusion\":\"%s\",\"name\":\"%s\"}", (NR>1?",":""), id, c, $0}' <<< "$JOBS" | sed 's/^/{"jobs":[/; s/$/]}/') ;;
  'repos/owner/repo/deployments?environment=prod&per_page=30') json='[{"id":3,"sha":"'"$SHA"'"},{"id":2,"sha":"bad"},{"id":1,"sha":"old"}]' ;;
  repos/owner/repo/deployments/2/statuses) json='[{"state":"failure"}]' ;;
  repos/owner/repo/deployments/1/statuses) json='[{"state":"success"}]' ;;
  "repos/owner/repo/compare/old...$SHA") json='{"commits":[{"sha":"c1"},{"sha":"c2"}]}' ;;
  repos/owner/repo/check-runs/*/annotations) json='[{"annotation_level":"failure","message":"Process completed with exit code 1."},{"annotation_level":"failure","message":"smoke failed: booking answered taken"}]' ;;
  *) echo "unexpected gh $*" >&2; exit 1 ;;
esac
jq_filter=${*: -1}
[ "$3" = --jq ] && jq_filter=$4
[ "$2" = --paginate ] && jq_filter=$5
jq -rc "$jq_filter" <<< "$json"  # gh --jq prints strings raw
STUB
cat > "$stubs/curl" << 'STUB'
#!/usr/bin/env bash
out=$CARD
case " $* " in *" https://api.anthropic.com/v1/messages "*) out=$CARD.claude; echo "$CLAUDE" ;; esac
while [ $# -gt 1 ]; do [ "$1" = --data ] && printf '%s' "$2" > "$out"; shift; done
STUB
chmod +x "$stubs/gh" "$stubs/curl"
export PATH="$stubs:$PATH" GITHUB_REPOSITORY=owner/repo GITHUB_RUN_ID=7 GITHUB_RUN_ATTEMPT=1 \
  TEAMS_WEBHOOK_URL=https://hook CARD="$stubs/card" TITLE=Release \
  SHA=0123456789abcdef0123456789abcdef01234567 SKIP_REASON="a newer commit took over" \
  PULLS='[{"title":"feat: x","number":12,"user":{"login":"dev"},"html_url":"https://pr"}]' \
  STAGES=$'Staging=release / staging\nSmoke=release / smoke\nProd=release / prod\nDev=dev'

failures=0
expect() { # expect <name> <jq expression that must be true of the posted card>
  rm -f "$CARD"
  if "$script" > /dev/null 2>&1 && jq -e "$2" "$CARD" > /dev/null; then echo "ok   $1"
  else echo "FAIL $1"; [ -f "$CARD" ] && jq -c '.attachments[0].content.body' "$CARD"; failures=$((failures + 1)); fi
}
facts='.attachments[0].content.body[] | select(.type == "FactSet") | .facts | map({(.title): .value}) | add'
texts='[.attachments[0].content.body[] | .text // empty]'

JOBS=$'1 success newest\n2 success release / staging / deploy-api / release api to staging\n3 success release / smoke / smoke staging\n4 success release / prod / deploy-api / release api to prod\n5 success dev / deploy-api / release api to dev' \
  CONTACT=smoke+smoke-7-1@finobo.dk expect "a passing release" \
  "(.attachments[0].content.body[0].text == \"✅ Release 0123456 passed\")
   and (.attachments[0].content.body[1].text == \"[feat: x (#12)](https://pr) by dev\")
   and ($facts == {Staging: \"✅ passed\", Smoke: \"✅ passed\", Prod: \"✅ passed\", Dev: \"✅ passed\", \"Smoke contact\": \"smoke+smoke-7-1@finobo.dk\"})"

# The workflow sets SHIPPED_SINCE_ENV only when prod got the release, so a failed one has none.
rm -f "$CARD.claude"
JOBS=$'1 success newest\n2 success release / staging / deploy-api / release api to staging\n3 failure release / smoke / smoke staging\n4 skipped release / promote\n5 skipped release / prod\n6 skipped dev' \
  CONTACT=smoke+smoke-7-1@finobo.dk ANTHROPIC_API_KEY=key CLAUDE='{}' expect "a failed smoke" \
  "(.attachments[0].content.body[0].text == \"❌ Release 0123456 failed\")
   and ($facts == {Staging: \"✅ passed\", Smoke: \"❌ failed\", Prod: \"⏭️ skipped: an earlier job failed\", Dev: \"⏭️ skipped: an earlier job failed\", \"Smoke contact\": \"smoke+smoke-7-1@finobo.dk\"})
   and (.attachments[0].content.body[3].text == \"**release / smoke / smoke staging**: smoke failed: booking answered taken\")
   and ($texts | index(\"**Shipped since the last prod release**\") == null)"
if [ -f "$CARD.claude" ]; then echo "FAIL a failed release called Claude"; failures=$((failures + 1)); fi

JOBS=$'1 success newest\n2 success release / staging / deploy-api / release api to staging\n3 cancelled release / smoke / smoke staging\n4 skipped release / promote\n5 skipped release / prod\n6 skipped dev' \
  expect "a release cancelled during smoke" \
  "(.attachments[0].content.body[0].text == \"⛔ Release 0123456 cancelled\")
   and (.attachments[0].content.body[0].color == \"Warning\")
   and ($facts == {Staging: \"✅ passed\", Smoke: \"⛔ cancelled\", Prod: \"⏭️ skipped: an earlier job was cancelled\", Dev: \"⏭️ skipped: an earlier job was cancelled\"})"

JOBS=$'1 failure resolve the release\'s images\n2 skipped deploy-api / release api\n3 skipped deploy-web / release web\n4 skipped deploy-entra-mail-router / release router' \
  TITLE=Rollback SKIP_REASON='' STAGES=$'Resolve=resolve the release\'s images\nAPI=deploy-api\nWeb=deploy-web\nRouter=deploy-entra-mail-router' \
  expect "a rollback whose resolve failed" \
  "(.attachments[0].content.body[0].text == \"❌ Rollback 0123456 failed\")
   and ($facts == {Resolve: \"❌ failed\", API: \"⏭️ skipped: an earlier job failed\", Web: \"⏭️ skipped: an earlier job failed\", Router: \"⏭️ skipped: an earlier job failed\"})"

JOBS=$'1 success newest\n2 skipped release\n3 skipped dev' PULLS='[]' expect "a commit a newer one took over, pushed without a PR" \
  "(.attachments[0].content.body[0].text == \"⏭️ Release 0123456 skipped\")
   and (.attachments[0].content.body[1].text == \"[fix: direct push](https://c) by Someone\")
   and ($facts.Prod == \"⏭️ skipped: a newer commit took over\")"

PULLS='[{"title":"feat(web): book from the calculator","number":12,"user":{"login":"dev"},"html_url":"https://pr","head":{"ref":"feat/PLAT-5-book"},"body":"## What\n\n<!-- one sentence -->\nCustomers can book a meeting.\n\n## Why\nx"}]' \
  SHIPPED_SINCE_ENV=prod ANTHROPIC_API_KEY=key CLAUDE='{"stop_reason":"end_turn","content":[{"type":"text","text":"Customers can now book from the calculator."}]}' \
  JOBS='1 success release / prod / deploy' STAGES='Prod=release / prod' expect "a release lists what it ships, summed up by Claude" \
  "(${texts}[2] == \"Customers can now book from the calculator.\")
   and ($texts | index(\"• [feat(web): book from the calculator (#12)](https://pr) by dev · [PLAT-5](https://finobo-aps.atlassian.net/browse/PLAT-5)\") != null)
   and ($texts | map(select(startswith(\"• \"))) | length == 1)"
if ! jq -e '.messages[0].content == "feat(web): book from the calculator\nCustomers can book a meeting." and .model == "claude-haiku-5-5"' "$CARD.claude" > /dev/null; then
  echo "FAIL Claude got the wrong request"; failures=$((failures + 1)); fi

PULLS='[{"title":"x","number":1,"user":{"login":"dev"},"html_url":"https://pr","head":{"ref":"b"},"body":null}]' \
  SHIPPED_SINCE_ENV=prod ANTHROPIC_API_KEY=key CLAUDE='{"stop_reason":"refusal","content":[]}' \
  JOBS='1 success release / prod / deploy' STAGES='Prod=release / prod' expect "a refused summary still posts the card" \
  "($texts | length == 4) and (${texts}[2] == \"**Shipped since the last prod release**\")"

rm -f "$CARD"
if TEAMS_WEBHOOK_URL='' "$script" > /dev/null 2>&1 || [ -f "$CARD" ]; then
  echo "FAIL no webhook: wanted an error and no post"; failures=$((failures + 1))
else echo "ok   no webhook fails"; fi

[ "$failures" -eq 0 ]
