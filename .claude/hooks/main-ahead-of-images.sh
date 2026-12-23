#!/usr/bin/env bash
# Says whether main carries commits that no published image was built from.
#
# `release-images.yml` has no push trigger, and its schedule is unreliable, so a merge can sit
# unbuilt for hours. `session-start.sh` calls this so that the next session notices.
#
# It only compares the two SHAs it is given and makes no network call. A successful dry run of
# the workflow counts as a build, so "in-sync" does not prove that an image was published.
#
# Usage:   main-ahead-of-images.sh <main-tip-sha> <last-successful-build-sha>
# Prints:  "in-sync" | "ahead <built-short> <main-short>" | "not-measurable <reason>"
# Exit:    always 0, since it must never fail a session start.
set -u

main_tip="${1-}"
built="${2-}"

# Both inputs report failure as text and not as an exit code: gh gives an empty string, jq
# over an empty list gives "null". Anything that is not a full lowercase SHA is not compared.
is_sha() {
  case "$1" in
    *[!0-9a-f]*) return 1 ;;
    *) [ "${#1}" -eq 40 ] ;;
  esac
}

if ! is_sha "$main_tip"; then
  echo "not-measurable main-tip"
  exit 0
fi

if ! is_sha "$built"; then
  echo "not-measurable last-build"
  exit 0
fi

if [ "$main_tip" = "$built" ]; then
  echo "in-sync"
  exit 0
fi

echo "ahead ${built:0:8} ${main_tip:0:8}"
