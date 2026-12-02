#!/usr/bin/env bash
# Keeps every `Isotope*@<version>` pin in the docs at <Version> of src/Isotope/Isotope.csproj (#72).
#
# Usage: scripts/docs-pins.sh [--write] [file...]
#        (default: every tracked file with a pin, except CHANGELOG.md, tests/ and scripts/fixtures/)
#
# Without --write it names each file:line whose pin differs. With --write it rewrites those pins; run
# `dotnet run scripts/gen-llms.cs` afterwards, since the generated docs copy them.
# Exit: 0 when every pin matches, 1 when one does not, 2 when there is no version, no pin or a missing file.
set -euo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
write=0
if [ "${1-}" = --write ]; then write=1; shift; fi
if [ $# -eq 0 ]; then
  cd "$repo"
  # Found by search, not by a list, so a pin in a new place cannot be missed.
  # shellcheck disable=SC2046 # one word per file: no tracked path holds a space
  set -- $(git grep -lE 'Isotope(\.[A-Za-z0-9_]+)*@[0-9]' -- ':!CHANGELOG.md' ':!tests/' ':!scripts/fixtures/')
fi
for file; do [ -f "$file" ] || { echo "no such file: $file" >&2; exit 2; }; done

VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo/src/Isotope/Isotope.csproj")
export VERSION
[[ $VERSION =~ ^[0-9]+\.[0-9]+\.[0-9]+([-+][0-9A-Za-z.+-]+)?$ ]] ||
  { echo "no usable <Version> in src/Isotope/Isotope.csproj: '$VERSION'" >&2; exit 2; }

# Isotope, Isotope.Mcp and any later Isotope.<Name>, but not owner/Isotope@sha. A version ends on a
# letter, a digit or `.*` (a floating pin is stale too), so a sentence's full stop is not part of it.
PIN='(?<![\w./-])(Isotope(?:\.\w+)*)@(\d(?:[\w.+-]*\w)?(?:\.\*)?)'
export PIN

if [ "$write" -eq 1 ]; then perl -pi -e 's/$ENV{PIN}/$1\@$ENV{VERSION}/g' "$@"; fi

perl -ne '
  while (/$ENV{PIN}/g) {
    $pins++;
    next if $2 eq $ENV{VERSION};
    $stale++;
    print "$ARGV:$.: $1\@$2 should be $1\@$ENV{VERSION}\n";
  }
  close ARGV if eof;
  END {
    printf "docs pins: %d checked, %d stale\n", $pins, $stale;
    $? = $stale ? 1 : $pins ? 0 : 2;
  }' "$@"
