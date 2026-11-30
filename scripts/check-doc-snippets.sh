#!/usr/bin/env bash
# Builds every complete C# snippet in the docs as a file-based app against src/Isotope, so a sample
# that drifts from the API fails CI (#24). Build only, never run: the samples start real tools.
#
# Usage: scripts/check-doc-snippets.sh [file...]   (default: README.md and docs/*.html)
#
# A snippet is complete, and built, when it is:
#   - a ```csharp block in a .md file whose first line is `#:package Isotope@...` or `#:project ...`;
#   - a <pre data-label="build.cs"> block in an .html file with the same first line;
#   - a <pre data-label="Example..."> block in an .html file (top-level statements; the
#     `#:project` line and `using Isotope;` are added).
# The directive line is replaced with `#:project <repo>/src/Isotope/Isotope.csproj`. Everything else
# (signatures, partial examples, a directive alone) is a fragment: counted as skipped, not built.
# Exit: 0 when every complete snippet builds, 1 otherwise (each failure names file:line).
set -uo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
project="$repo/src/Isotope/Isotope.csproj"
if [ $# -eq 0 ]; then cd "$repo" && set -- README.md docs/*.html; fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# One directory per snippet: <n>/snippet.cs plus <n>/origin (file:line) or <n>/fragment.
for file in "$@"; do
  awk -v file="$file" -v work="$work" -v start="$(find "$work" -mindepth 1 -maxdepth 1 | wc -l)" '
    function decode(s) {
      gsub(/<[^>]*>/, "", s)                       # <span class="c"> comment markup
      gsub(/&lt;/, "<", s); gsub(/&gt;/, ">", s); gsub(/&quot;/, "\"", s); gsub(/&#39;/, "\047", s)
      gsub(/&amp;/, "\\&", s)
      return s
    }
    function open_block(kind) { n++; lines = 0; at = FNR; mode = kind }
    function close_block(   dir, first, complete, i) {
      dir = work "/" (start + n)
      system("mkdir -p \"" dir "\"")
      first = body[1]
      complete = (first ~ /^#:(package Isotope@|project )/ && lines > 1) || mode == "example"
      if (!complete) { print file ":" at > (dir "/fragment"); close(dir "/fragment"); mode = ""; return }
      print file ":" at > (dir "/origin")
      print "#:project " project > (dir "/snippet.cs")
      i = (first ~ /^#:/) ? 2 : 1
      if (mode == "example") print "using Isotope;" > (dir "/snippet.cs")
      for (; i <= lines; i++) print body[i] > (dir "/snippet.cs")
      close(dir "/snippet.cs"); close(dir "/origin"); mode = ""
    }
    # Markdown
    mode == "" && /^```csharp[[:space:]]*$/ { open_block("md"); next }
    mode == "md" && /^```[[:space:]]*$/ { close_block(); next }
    mode == "md" { body[++lines] = $0; next }
    # HTML: <pre data-label="..."><code>...</code></pre>, on one line or several
    mode == "" && /<pre data-label="(build\.cs|Example[^"]*)"><code>/ {
      open_block($0 ~ /data-label="build\.cs"/ ? "html" : "example")
      sub(/.*<pre data-label="[^"]*"><code>/, "")
    }
    mode == "html" || mode == "example" {
      last = sub(/<\/code><\/pre>.*/, "")
      body[++lines] = decode($0)
      if (last) close_block()
    }
  ' project="$project" "$file" || exit 2
done

built=0; skipped=0; failed=0
for dir in "$work"/*/; do
  if [ -f "$dir/fragment" ]; then skipped=$((skipped + 1)); continue; fi
  origin=$(cat "$dir/origin")
  if out=$(dotnet build "$dir/snippet.cs" -nologo -v q 2>&1); then
    built=$((built + 1))
  else
    failed=$((failed + 1))
    echo "FAIL   $origin"
    printf '%s\n' "$out" | grep -E 'error [A-Z]+[0-9]+' | sed -e 's|.*/snippet.cs|snippet.cs|' -e 's/^/       /' | sort -u
  fi
done

echo "doc snippets: $built built, $failed failed, $skipped fragments skipped"
[ "$failed" -eq 0 ]
