#!/usr/bin/env bash
# Joins the raw cobertura files under artifacts/coverage/raw into the first-party report
# (ADR 0044). Argument: the number of raw files there must be.
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
artifacts="$root/artifacts/coverage"
expected="${1:?usage: coverage-report.sh <number of raw reports>}"

actual=$(find "$artifacts/raw" -name '*.cobertura.xml' -type f | wc -l)
if [[ "$expected" -eq 0 || "$actual" -ne "$expected" ]]; then
  echo "::error::Expected $expected coverage reports, found $actual" >&2
  exit 1
fi

cd "$root"
dotnet tool run reportgenerator \
  "-reports:$artifacts/raw/**/*.cobertura.xml" \
  "-targetdir:$artifacts" \
  "-reporttypes:Html;Cobertura;JsonSummary;TextSummary;MarkdownSummaryGithub" \
  "-assemblyfilters:+Jobbliggaren.Domain;+Jobbliggaren.Application;+Jobbliggaren.Infrastructure;+Jobbliggaren.Api;+Jobbliggaren.Worker;-Jobbliggaren.Migrate;-*.UnitTests;-*.IntegrationTests;-*.Architecture.Tests" \
  "-classfilters:-Jobbliggaren.Api.Migrations.*;-*.Migrations.*;-Mediator.*;-*.OpenApi.Generated.*" \
  "-filefilters:-**/Migrations/*.cs;-**/obj/**;-**/*.g.cs;-**/*.Generated.cs;-**/Program.cs"

echo ""
echo "Coverage-rapport:  $artifacts/index.html"
echo "Maskinläsbar:      $artifacts/Summary.json"
echo "PR-läsbar:         $artifacts/Summary.txt"
