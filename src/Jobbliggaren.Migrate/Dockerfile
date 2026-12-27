# Jobbliggaren.Migrate Dockerfile — one-shot DDL-init console-app (STEG 14b).
# Build context: repo root (`docker build -f src/Jobbliggaren.Migrate/Dockerfile .`).
#
# Image-strategi: aspnet:10.0-noble runtime (ej minimal runtime) sedan F2-P8a.5
# ADR 0033 — Jobbliggaren.Infrastructure har transitiva ASP.NET-deps (Mediator/
# Hangfire/EF pipeline-behaviors). Tidigare runtime:10.0 (minimal) gav exit 150
# "Microsoft.AspNetCore.App not found". Samma image-bas som Worker.
#
# Project-dependencies (ADR 0033 amendment 2026-05-12 — Phase E EF Core MigrateAsync):
#   Jobbliggaren.Migrate -> Jobbliggaren.Infrastructure -> Jobbliggaren.Application -> Jobbliggaren.Domain
#   Jobbliggaren.Migrate -> Jobbliggaren.Migrate.Provisioning   (löv: noll Project-/PackageReference)
# Grafen är INTE en enda kedja, och det spelade roll: #1232 lade till Provisioning-grenen,
# COPY-listorna nedan fick den inte, och `migrate`-imagen gick inte att bygga medan
# `dotnet build` var grön utanför containern. Byggkontexten är ett HANDHÅLLET URVAL —
# alla csproj + källfiler för transitiva refs måste kopieras hit för att
# `dotnet restore` + `dotnet publish` ska lyckas, och ett nytt src-projekt har därför
# en andra, icke-uppenbar skyldighet i den här filen. `images`-jobbet i CI är grinden
# som fäller det; verifiera med en riktig `docker build`, aldrig med `dotnet build`.

# ---------------------------------------------------------------------------
# Stage 1: build + publish
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props Jobbliggaren.sln .editorconfig ./

COPY src/Jobbliggaren.Domain/Jobbliggaren.Domain.csproj src/Jobbliggaren.Domain/
COPY src/Jobbliggaren.Application/Jobbliggaren.Application.csproj src/Jobbliggaren.Application/
COPY src/Jobbliggaren.Infrastructure/Jobbliggaren.Infrastructure.csproj src/Jobbliggaren.Infrastructure/
COPY src/Jobbliggaren.PdfReader/Jobbliggaren.PdfReader.csproj src/Jobbliggaren.PdfReader/
COPY src/Jobbliggaren.Migrate.Provisioning/Jobbliggaren.Migrate.Provisioning.csproj src/Jobbliggaren.Migrate.Provisioning/
COPY src/Jobbliggaren.Migrate/Jobbliggaren.Migrate.csproj src/Jobbliggaren.Migrate/

# #2556: `replay-cv-import` starts the CV reader for every stored original, on one CPU. ReadyToRun, as in the API's image.
RUN dotnet restore src/Jobbliggaren.Migrate/Jobbliggaren.Migrate.csproj \
    --use-current-runtime \
    /p:PublishReadyToRun=true

COPY src/Jobbliggaren.Domain/ src/Jobbliggaren.Domain/
COPY src/Jobbliggaren.Application/ src/Jobbliggaren.Application/
COPY src/Jobbliggaren.Infrastructure/ src/Jobbliggaren.Infrastructure/
COPY src/Jobbliggaren.PdfReader/ src/Jobbliggaren.PdfReader/
COPY src/Jobbliggaren.Migrate.Provisioning/ src/Jobbliggaren.Migrate.Provisioning/
COPY src/Jobbliggaren.Migrate/ src/Jobbliggaren.Migrate/

RUN --mount=type=secret,id=sixlabors_license,required=true dotnet publish src/Jobbliggaren.Migrate/Jobbliggaren.Migrate.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    --use-current-runtime \
    --self-contained false \
    /p:PublishReadyToRun=true \
    /p:UseAppHost=false \
    /p:SixLaborsLicenseFile=/run/secrets/sixlabors_license

# ---------------------------------------------------------------------------
# Stage 2: runtime — aspnet:10.0-noble (krävs av Infrastructure-projektets
# transitiva ASP.NET-deps trots att Migrate själv är HTTP-fri console-app).
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime

RUN apt-get update \
    && apt-get install -y --no-install-recommends --only-upgrade libssl3t64 openssl libc6 libc-bin \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .
COPY licenses/SixLabors.ImageSharp/ /app/licenses/SixLabors.ImageSharp/

# Non-root run (default `app`-user uid 1654 sedan .NET 8).
USER app

# One-shot — task körs en gång och exitar (ECS task-def utan service-restart).
ENTRYPOINT ["dotnet", "Jobbliggaren.Migrate.dll"]
