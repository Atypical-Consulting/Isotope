#!/usr/bin/env bash
# Builds a class-based app against a packed Isotope nupkg, outside the repository, and checks that its
# targets really run, both with `dotnet run` and as a Native AOT binary (#81). This is what proves the
# generator is in the package: nothing here references the repository's projects.
#
# Usage: scripts/check-package.sh <feed folder> <version>
#        scripts/check-package.sh artifacts/pkg 0.2.0
# Exit: 0 when everything works, 1 at the first thing that does not, 2 on a usage error.
set -uo pipefail

[ $# -eq 2 ] || { echo "usage: $0 <feed folder> <version>" >&2; exit 2; }
repo=$(cd "$(dirname "$0")/.." && pwd)
feed=$(cd "$1" && pwd) || exit 2
version=$2
nupkg="$feed/Isotope.$version.nupkg"
[ -f "$nupkg" ] || { echo "no such package: $nupkg" >&2; exit 2; }

# Private to this run: the published package of the same version must not be used instead.
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export NUGET_PACKAGES="$work/packages"
app="$work/app"
mkdir "$app"
fail() { echo "FAIL   $1"; [ -f "$work/log" ] && sed 's/^/       /' "$work/log"; exit 1; }

entries=$(unzip -Z1 "$nupkg") || fail "cannot read $nupkg"
grep -qx 'analyzers/dotnet/cs/Isotope.Generator.dll' <<<"$entries" || fail "the generator is not in $nupkg"
nuspec=$(unzip -p "$nupkg" Isotope.nuspec) || fail "cannot read the nuspec of $nupkg"
if grep -q '<dependency ' <<<"$nuspec"; then fail "the package has a dependency"; fi

# Isotope comes from the feed only; the Native AOT compiler and runtime from nuget.org.
cat > "$app/nuget.config" <<XML
<configuration>
  <packageSources>
    <clear />
    <add key="local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="Isotope" /><package pattern="Isotope.DotNet" /><package pattern="Isotope.Mcp" /></packageSource>
    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
  </packageSourceMapping>
</configuration>
XML
sed "s/VERSION$/$version/" "$repo/scripts/fixtures/package/build.cs" > "$app/build.cs"
cd "$app" || exit 1

# run <expected exit code> <what> <command...>
run() {
  local expected=$1 what=$2 code=0
  shift 2
  "$@" > "$work/log" 2>&1 || code=$?
  [ "$code" -eq "$expected" ] || fail "$what: exit code $code instead of $expected"
}
expect() { grep -Eq "$1" "$work/log" || fail "no line like: $1"; }

# check <name> <command...>: the same targets, whichever way the app was built
check() {
  local name=$1
  shift
  run 0 "$name lists the targets" "$@"
  expect '^  show-help \(depends on: show-version\)$'
  run 0 "$name runs real commands" "$@" show-help
  expect '^[0-9]+\.[0-9]+\.[0-9]+'
  expect '^Microsoft\.NETCore\.App '
  expect '^OK     show-version '
  expect '^OK     show-help '
  run 1 "$name reports a failed check" "$@" check-nothing
  expect '^FAIL   check-nothing: the check ran'
  run 1 "$name reports a missing option" "$@" push
  expect "^FAIL   push: missing parameter 'api-key'"
  run 1 "$name reads an option" "$@" show-version --tool no-such-tool
  expect '^FAIL   show-version: .*no-such-tool'
  echo "OK     $name"
}

run 0 "dotnet build" dotnet build build.cs
check "dotnet run" dotnet run build.cs --
run 0 "dotnet publish" dotnet publish build.cs -o out
# A JIT publish would leave the managed DLL beside the launcher.
[ ! -f out/build.dll ] || fail "the publish is not Native AOT"
check "Native AOT" ./out/build

# The net10.0 assembly (ADR 0001). As Native AOT, it needs no .NET 10 runtime on this machine. C# 15 is not
# the default language of net10.0, and a target that returns a Step needs its unions.
{ head -n 1 build.cs; printf '#:property %s\n' TargetFramework=net10.0 LangVersion=15.0; tail -n +2 build.cs; } > net10.cs
run 0 "dotnet publish for net10.0" dotnet publish net10.cs -o out10
[ ! -f out10/net10.dll ] || fail "the net10.0 publish is not Native AOT"
check "Native AOT on net10.0" ./out10/net10

# Isotope.Mcp alone brings Isotope in, and the generator with it. The nuspec of a package that depends on
# Isotope says exclude="Analyzers", yet the SDK loads the generator: this fails the day it stops.
[ -f "$feed/Isotope.Mcp.$version.nupkg" ] || fail "no Isotope.Mcp.$version.nupkg in $feed"
sed -e 's/^#:package Isotope@/#:package Isotope.Mcp@/' -e 's/^using Isotope;/using Isotope; using Isotope.Mcp;/' \
  -e 's/^return .*/return await IsotopeMcp.Run(new PackageBuild(args));/' \
  build.cs > mcp.cs
run 0 "dotnet build with Isotope.Mcp alone" dotnet build mcp.cs
check "Isotope.Mcp alone" dotnet run mcp.cs --
# The server starts, and ends with 0 at the end of its input. Without IsotopeMcp, `--mcp` is a usage error (2).
run 0 "Isotope.Mcp alone serves MCP" dotnet run mcp.cs -- --mcp < /dev/null

# Mistakes in a build class are compile errors, each where it is made, and CS0534 does not bury them (#82).
sed "s/VERSION$/$version/" "$repo/scripts/fixtures/package/wrong.cs" > wrong.cs
run 1 "dotnet build of a wrong class" dotnet build wrong.cs
for expected in '11,20\): error ISO001' '14,20\): error ISO002' '15,9\): error ISO003' '18,9\): error ISO004' '21,9\): error ISO003' \
  '24,24\): error ISO005'; do
  expect "wrong\.cs\($expected"
done
[ "$(grep -oE 'error [A-Z]+[0-9]+' "$work/log" | sort -u | grep -v ISO)" = "" ] || fail "an error that is not an ISO one"
for id in iso001 iso002 iso003 iso004 iso005; do
  grep -q "id=\"$id\"" "$repo/docs/api.html" || fail "the help link of $id leads nowhere"
done
echo "OK     mistakes are compile errors"

# Isotope.DotNet alone, the same way (#83). Its six commands run for real on a library and a test project:
# a later SDK that refuses one of their arguments fails here.
[ -f "$feed/Isotope.DotNet.$version.nupkg" ] || fail "no Isotope.DotNet.$version.nupkg in $feed"
tunit=$(sed -n 's:.*Include="TUnit" Version="\([^"]*\)".*:\1:p' "$repo/Directory.Packages.props")
[ -n "$tunit" ] || fail "no TUnit version in Directory.Packages.props"
app="$work/dotnet"
mkdir -p "$app/src/Lib" "$app/tests/T" "$app/feed"
cp "$work/app/nuget.config" "$app"
sed "s/VERSION$/$version/" "$repo/scripts/fixtures/package/dotnet.cs" > "$app/build.cs"
echo '{"test":{"runner":"Microsoft.Testing.Platform"}}' > "$app/global.json"
cat > "$app/src/Lib/Lib.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>
XML
cat > "$app/tests/T/T.csproj" <<XML
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><PackageReference Include="TUnit" Version="$tunit" /></ItemGroup>
</Project>
XML
echo 'public class Tests { [Test] public async Task One() => await Assert.That("a".Length).IsEqualTo(1); }' > "$app/tests/T/Tests.cs"
cd "$app" || exit 1
run 0 "Isotope.DotNet alone runs its six commands" dotnet run build.cs -- test publish push
for target in restore compile test pack publish push; do expect "^OK     $target "; done
expect 'succeeded: 1'
[ -f pub/Lib.dll ] || fail "publish wrote no pub/Lib.dll"
[ -f feed/Lib.1.2.3.nupkg ] || fail "pack and push left no feed/Lib.1.2.3.nupkg"
# Without global.json the same command goes to VSTest. The library has no tests: this only proves that VSTest
# accepts the arguments (it refuses --project, for one).
rm global.json
run 0 "VSTest accepts the arguments of DotNet.Test" dotnet run build.cs -- test --tests src/Lib
echo "OK     Isotope.DotNet alone"
