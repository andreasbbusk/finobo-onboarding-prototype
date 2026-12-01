#!/usr/bin/env bash
# The git skill's §8 branch-name format, for CI's repo-conventions job and Claude's
# jira-branch-guard.sh hook. Prints `keyed` for <type>/<PLAT|MARKETING>-<n>-<kebab> or
# integration/PLAT-<n>-<kebab>, `keyless` for the doc/skill-only <type>/<kebab>, and exits 1
# for any other name. Whether a keyless name is allowed depends on the changed files, which the
# callers check. Usage: branch-name.sh <branch>
set -euo pipefail

# config-conventional's type-enum (git skill §2); branch-name.test.sh fails when the two drift.
types='build|chore|ci|docs|feat|fix|perf|refactor|revert|style|test'
kebab='[a-z0-9]+(-[a-z0-9]+)*'

if [[ $1 =~ ^(($types)/(PLAT|MARKETING)|integration/PLAT)-[0-9]+-$kebab$ ]]; then
  echo keyed
elif [[ $1 =~ ^($types)/$kebab$ ]]; then
  echo keyless
else
  exit 1
fi
