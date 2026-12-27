#!/usr/bin/env bash
# Starts the API program in an image built from the Dockerfile that ships, with invented settings and no
# database or Redis to reach (#2556).
#
#   api-start-in-image.sh <image>
#
# It proves that the API program loads and runs its start from the Release ReadyToRun files, its services and the check
# that the CV reader is there included, as far as its own check that Redis answers. It does not prove that the API
# serves requests (#2651).
set -euo pipefail

image=${1:?usage: api-start-in-image.sh <image>}

# What the API writes itself when Redis does not answer (ApiRedisStartupValidator).
own='Redis startup verification failed.'
# What the runtime writes when the published files do not load.
loader='Could not load file or assembly|BadImageFormatException|TypeLoadException|MissingMethodException|FileNotFoundException|Failed to create CoreCLR|hostfxr|The application to execute does not exist'

code=0
output=$(timeout 60 docker run --rm --network none --memory 1024m --memory-swap 1024m \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e ForwardedHeaders__KnownNetworks__0=172.16.0.0/12 \
  -e "ConnectionStrings__Postgres=Host=none.invalid;Database=none;Username=none;Password=none" \
  -e "ConnectionStrings__Redis=none.invalid:6379,user=api-persistent,password=none" \
  -e "ConnectionStrings__VolatileRedis=none.invalid:6379,user=api-volatile,password=none" \
  --entrypoint dotnet "$image" /app/Jobbliggaren.Api.dll 2>&1) || code=$?

if [ "$code" -eq 0 ] || [ "$code" -eq 124 ] || ! grep -qF "$own" <<<"$output" || grep -qE "$loader" <<<"$output"; then
  printf '%s\n' "$output" | tail -40
  echo "::error::the API in $image did not start as far as its own check of Redis (exit $code)"
  exit 1
fi
echo "the API started as far as its own check of Redis (exit $code)"
