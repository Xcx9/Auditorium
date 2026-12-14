#!/usr/bin/env bash
set -euo pipefail

report_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
repo_dir=${1:-$(cd -- "$report_dir/../.." && pwd)}
mode=${2:-unit}
if [[ "$mode" != unit && "$mode" != full ]]; then
    printf 'Режим должен быть unit или full\n' >&2
    exit 1
fi

run_dir=$(mktemp -d)
trap 'rm -rf -- "$run_dir"' EXIT
for project in Auditorium.Core Auditorium.Infrastructure Auditorium.Tests; do
    mkdir "$run_dir/$project"
    tar -C "$repo_dir/$project" --exclude=bin --exclude=obj --exclude='*.db*' --exclude='*.sqlite*' -cf - . |
        tar -C "$run_dir/$project" -xf -
done

results_dir="$report_dir/results-$(date +%Y%m%d-%H%M%S)-$mode"
mkdir -p "$results_dir"
selection=()
if [[ "$mode" == unit ]]; then
    selection=(--filter 'FullyQualifiedName~Auditorium.Tests.Unit')
fi
dotnet test "$run_dir/Auditorium.Tests/Auditorium.Tests.csproj" -m:1 \
    -p:UseSharedCompilation=false -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true \
    "${selection[@]}" --collect:"XPlat Code Coverage" \
    --settings "$report_dir/coverage.runsettings" \
    --results-directory "$results_dir" --logger 'trx;LogFileName=tests.trx' |
    tee "$results_dir/run.log"
