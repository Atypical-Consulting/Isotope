#!/usr/bin/env bash
# Compiles each generated wrapper against the trivial harness (warnings as errors, repo analyzers,
# XML docs checked) and runs it. Usage: spikes/wrap/compile.sh [Tool...]
cd "$(dirname "$0")/harness" || exit 2
status=0
for t in "${@:-Dotnet Gh Git Docker Kubectl Cargo Npm Rg}"; do
  for tool in $t; do
    start=$(date +%s)
    if out=$(dotnet build -p:Tool="$tool" --no-incremental -nologo -v q 2>&1); then
      printf '%s\tcompile OK (%ss)\t%s\n' "$tool" "$(( $(date +%s) - start ))" "$(dotnet bin/Debug/net11.0/Harness.dll)"
    else
      status=1
      printf '%s\tcompile FAILED\n' "$tool"
      echo "$out" | grep -E 'error|warning' | sort -u | head -10
    fi
  done
done
exit $status
