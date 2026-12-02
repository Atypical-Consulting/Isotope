#!/usr/bin/env bash
# Builds every complete C# snippet in the docs as a file-based app against src/Isotope,
# src/Isotope.DotNet or src/Isotope.Mcp, so a sample that drifts from the API fails CI (#24). Build
# only, never run: the samples start real tools.
#
# Usage: scripts/check-doc-snippets.sh [file...]
#        (default: README.md, src/*/README.md and docs/*.html)
#
# A snippet is complete, and built, when it is:
#   - a ```csharp block in a .md file whose first line is `#:package Isotope@...`,
#     `#:package Isotope.DotNet@...`, `#:package Isotope.Mcp@...` or `#:project ...`;
#   - a <pre data-label="build.cs"> block in an .html file with the same first line;
#   - a <pre data-label="Example..."> block in an .html file (top-level statements; the
#     `#:project` line, and `using Isotope;` when missing, are added).
# Each of these directives becomes a `#:project` line for the project it names, so a sample may use
# several packages (#83). A snippet without a directive gets src/Isotope, plus src/Isotope.Mcp when it
# has a `using Isotope.Mcp;` line (#59) and src/Isotope.DotNet when it calls `DotNet.` (#83). Warnings
# are errors, as in the repo. Other ```csharp blocks, <pre data-label="C#"> blocks and a directive
# alone are fragments: counted as skipped, not built. In html blocks, tags are stripped and only
# &lt; &gt; &amp; &quot; &#39; &#x27; &apos; are decoded.
# Exit: 0 when every complete snippet builds, 1 when one does not (each failure names file:line) or
# none was found, 2 when a block is never closed.
set -uo pipefail

repo=$(cd "$(dirname "$0")/.." && pwd)
if [ $# -eq 0 ]; then cd "$repo" && set -- README.md src/*/README.md docs/*.html; fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# `#:project` does not bring the generator that a build class needs, so MSBuild adds it here (#81). A
# build class keeps targets that could be static (CA1822).
cat > "$work/Directory.Build.targets" <<XML
<Project>
  <PropertyGroup Condition="'\$(FileBasedProgram)' == 'true'">
    <NoWarn>\$(NoWarn);CA1822</NoWarn>
  </PropertyGroup>
  <ItemGroup Condition="'\$(FileBasedProgram)' == 'true'">
    <ProjectReference Include="$repo/src/Isotope.Generator/Isotope.Generator.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
</Project>
XML

# One directory per snippet: <n>/snippet.cs plus <n>/origin (file:line) or <n>/fragment.
for file in "$@"; do
  awk -v file="$file" -v work="$work" -v start="$(find "$work" -mindepth 1 -maxdepth 1 | wc -l)" '
    function decode(s) {
      gsub(/<[^>]*>/, "", s)                       # <span class="c"> comment markup
      gsub(/&lt;/, "<", s); gsub(/&gt;/, ">", s); gsub(/&quot;/, "\"", s)
      gsub(/&#39;|&#x27;|&apos;/, "\047", s)
      gsub(/&amp;/, "\\&", s)
      return s
    }
    function open_block(kind) { n++; lines = 0; at = FNR; mode = kind }
    function is_reference(line) { return line ~ /^#:(package Isotope(\.(DotNet|Mcp))?@|project .*Isotope(\.(DotNet|Mcp))?\.csproj)/ }
    function project(name) { return "#:project " repo "/src/" name "/" name ".csproj" }
    function project_of(line) {
      return project(line ~ /Isotope\.Mcp/ ? "Isotope.Mcp" : line ~ /Isotope\.DotNet/ ? "Isotope.DotNet" : "Isotope")
    }
    function close_block(   dir, first, complete, i, using, mcp, dotnet, out) {
      dir = work "/" (start + n)
      system("mkdir -p \"" dir "\"")
      first = body[1]
      complete = mode == "example" || (mode != "fragment" && is_reference(first) && lines > 1)
      if (!complete) { print file ":" at > (dir "/fragment"); close(dir "/fragment"); mode = ""; return }
      print file ":" at > (dir "/origin")
      out = dir "/snippet.cs"
      for (i = 1; i <= lines; i++) {
        if (body[i] == "using Isotope;") using = 1
        if (body[i] == "using Isotope.Mcp;") mcp = 1
        if (body[i] ~ /(^|[^A-Za-z0-9_.])DotNet\./) dotnet = 1
        if (is_reference(body[i])) print project_of(body[i]) > out
      }
      if (!is_reference(first)) {   # otherwise the directives name every project
        print project("Isotope") > out
        if (mcp) print project("Isotope.Mcp") > out
        if (dotnet) print project("Isotope.DotNet") > out
      }
      print "#:property TreatWarningsAsErrors=true" > out
      if (!using) print "using Isotope;" > out
      for (i = 1; i <= lines; i++) if (!is_reference(body[i])) print body[i] > out
      close(dir "/snippet.cs"); close(dir "/origin"); mode = ""
    }
    # Markdown
    mode == "" && /^```csharp[[:space:]]*$/ { open_block("md"); next }
    mode == "md" && /^```[[:space:]]*$/ { close_block(); next }
    mode == "md" { body[++lines] = $0; next }
    # HTML: <pre data-label="..."><code>...</code></pre>, on one line or several
    mode == "" && /<pre[^>]*data-label="(build\.cs|Example[^"]*|C#)"[^>]*><code[^>]*>/ {
      open_block($0 ~ /data-label="build\.cs"/ ? "html" : $0 ~ /data-label="C#"/ ? "fragment" : "example")
      sub(/.*<pre[^>]*data-label="[^"]*"[^>]*><code[^>]*>/, "")
    }
    mode != "" && mode != "md" {
      last = sub(/<\/code><\/pre>.*/, "")
      body[++lines] = decode($0)
      if (last) close_block()
    }
    END { if (mode != "") { print file ":" at ": the block is never closed" > "/dev/stderr"; exit 1 } }
  ' repo="$repo" "$file" || exit 2
done

built=0; skipped=0; failed=0
shopt -s nullglob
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
[ $((built + failed)) -gt 0 ] || { echo "no complete snippet found in: $*"; exit 1; }
[ "$failed" -eq 0 ]
