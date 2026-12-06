#!/usr/bin/env bash
# Next semantic version from Conventional Commits since the last vX.Y.Z tag (docs/cicd/PIPELINE.md).
#   next-version.sh [auto|patch|minor|major] [notes-file]
# Prints the version (no "v"). auto: a breaking change (`type!:` or a `BREAKING CHANGE:` footer) -> major,
# feat -> minor, fix/perf -> patch; anything else alone is not a release and exits 3.
# With notes-file, writes release notes grouped by type.
set -euo pipefail

bump="${1:-auto}"
notes="${2:-}"

last="$(git describe --tags --abbrev=0 --match 'v[0-9]*.[0-9]*.[0-9]*' 2>/dev/null || true)"
range="${last:+$last..}HEAD"
IFS=. read -r major minor patch <<<"${last#v}"
major="${major:-0}" minor="${minor:-0}" patch="${patch:-0}"

subjects="$(git log --no-merges --format='%s' "$range")"
bodies="$(git log --no-merges --format='%b' "$range")"

if [[ "$bump" == auto ]]; then
  if grep -qE '^[a-z]+(\([^)]*\))?!:' <<<"$subjects" || grep -q '^BREAKING[ -]CHANGE:' <<<"$bodies"; then bump="major"
  elif grep -qE '^feat(\([^)]*\))?:' <<<"$subjects"; then bump="minor"
  elif grep -qE '^(fix|perf)(\([^)]*\))?:' <<<"$subjects"; then bump="patch"
  else echo "No feat, fix, perf or breaking commits since ${last:-the first commit}: nothing to release." >&2; exit 3
  fi
fi

case "$bump" in
  major) major=$((major + 1)); minor=0; patch=0 ;;
  minor) minor=$((minor + 1)); patch=0 ;;
  patch) patch=$((patch + 1)) ;;
  *) echo "bump must be auto, patch, minor or major" >&2; exit 2 ;;
esac
version="$major.$minor.$patch"

if [[ -n "$notes" ]]; then
  section() { # title, subject regex
    local lines
    lines="$(git log --no-merges --format='%s (%h)' "$range" | grep -E "$2" | sed -E 's/^[a-z]+(\(([^)]*)\))?!?: /- **\2** /; s/- \*\*\*\* /- /' || true)"
    [[ -n "$lines" ]] && printf '### %s\n\n%s\n\n' "$1" "$lines"
    return 0
  }
  {
    printf '## v%s\n\n' "$version"
    section 'Breaking changes' '^[a-z]+(\([^)]*\))?!:'
    section 'Features' '^feat(\([^)]*\))?:'
    section 'Fixes' '^fix(\([^)]*\))?:'
    section 'Performance' '^perf(\([^)]*\))?:'
    printf '**Changes since %s:** %s commits.\n' "${last:-the first commit}" "$(git rev-list --no-merges --count "$range")"
  } > "$notes"
fi

echo "$version"
