#!/usr/bin/env bash
# In-repo coverage-mätning (ADR 0044). Paritets-tvilling till
# scripts/coverage.ps1 (Windows-primär). CI kör samma svit i delar: scripts/ci-tests.sh.
#
# Princip: rå cobertura per testprojekt lämnas OFILTRERAD (audit-trail);
# ReportGenerator producerar den filtrerade first-party-rapporten + en
# maskinläsbar summary. Filtrering sker report-time — rådatan förstörs aldrig.
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
artifacts="$root/artifacts/coverage"

rm -rf "$artifacts"
mkdir -p "$artifacts/raw"

dotnet tool restore

export ASPNETCORE_ENVIRONMENT=Development
dotnet test --solution "$root/Jobbliggaren.sln" -c Release --results-directory "$artifacts/raw" \
  -- --coverage --coverage-output-format cobertura

# StubCvReader is a program the tests start, with no tests of its own.
expected=$(grep -E '^Project.*"tests\\.*\.csproj"' "$root/Jobbliggaren.sln" | grep -vc 'StubCvReader\.csproj"')
bash "$root/scripts/coverage-report.sh" "$expected"
