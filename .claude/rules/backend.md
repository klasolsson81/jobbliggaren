---
paths:
  - "src/**"
  - "Directory.Packages.props"
  - "Directory.Build.props"
---

# Backend

## 2.1 The EF Core boundary (ADR 0009, `DomainLayerTests`)

- **Package.** Domain: no EF Core at all. Application: `Microsoft.EntityFrameworkCore`
  only, never Npgsql, `*.Relational`, a provider or EF Identity.
- **Port.** Application reaches the database through `IAppDbContext`. Core EF over its
  `DbSet`s is fine: `Include`, `IgnoreQueryFilters`, `ExecuteUpdate`, `EF.Property`.
- **Member, the trap the package check misses.** Some members behind core-looking names
  are provider extensions. `EF.Functions.Like` is core; `ILike`, `JsonExists` and
  `AsSplitQuery` are not. A query that needs one goes behind an Application-owned port
  implemented in Infrastructure. Never add the package to `Jobbliggaren.Application.csproj`.

## 2.2 Domain and CQRS

- No public setters. State changes go through methods with preconditions and raise
  domain events. Aggregates are testable without a database.
- `Mediator.SourceGenerator`, not MediatR. Pipeline: Logging, Validation, Authorization,
  UnitOfWork. One handler does one thing.

## 2.5 Performance

ADR 0045 holds the budgets (hot-path latency, Core Web Vitals, Worker memory). A change
that breaks one is fixed, or the reason stands in the PR.

## 3. C#

- Value objects are `record struct` or `readonly record class`. Exposed collections are
  `IReadOnlyList<T>`, never `List<T>`. Strongly-typed IDs everywhere.
- Names: `SubmitApplicationCommand`, `<Verb><Noun>CommandHandler`, `Async` suffix, tests
  `<Class>_<Scenario>_<Expected>`. Not `*Service`: name it by what it does.
- `CancellationToken` all the way through. `Task.Run` only for CPU work.
- **Expected failure:** `Result<T>` with a `DomainError`, built only with its factories
  (`Validation` 400, `NotFound` 404, `Conflict` 409, `Gone` 410). A raw `new DomainError`
  silently becomes 400. `DomainError.ToProblemResult()` is the only place that maps a
  status; never match on `Code` in an endpoint. A 401 stays in the endpoint.
- **Unexpected failure:** a specific exception (`DomainException` 400,
  `NotFoundException` 404), never `new Exception(...)`, and no catch-all without action.

## 3.6 Queries

- `IAppDbContext` directly in the handler, `AsNoTracking()` for reads, projection to
  DTOs, pagination with a separate count. A specification only for a filter used 3+ times.
- **A bulk-load job runs ANALYZE on the table it loaded**, once per completed run, when
  the table is read-only between runs and a column of it reaches a `WHERE`, join,
  `ORDER BY`, `GROUP BY` or `DISTINCT`. Skip it only where `last_autoanalyze` shows that
  autovacuum does the work. Example: `ScbCompanyRegisterStore.AnalyzeAsync`.
- `RuleForEach` skips null elements, and JSON lets them in: add a `NotNull` rule per element.
- Npgsql writes only offset 0 to `timestamptz`. The InMemory provider does not show the error.
- Dropping a column drops its indexes without a word in the migration. Recreate them.

## 5. Never

Repositories over EF Core, AutoMapper across the Domain boundary, magic strings, `dynamic`,
stateful static helpers, sync I/O in a request, unpaginated lists, hardcoded configuration
(use `IOptions<T>`), impersonation without an audit event. High-sensitivity personal data is
encrypted through `IDataKeyProvider` (ADR 0049, 0066).

## 11. Configuration and e-mail

- **Dev-boot contract.** A new option that the Api or Worker refuses to start without is
  added to `src/Jobbliggaren.Api/appsettings.Local.json.example` and to
  `docs/runbooks/local-dev-setup.md` (§2.4 and §7) in the same PR. Otherwise the next
  local start crashes on one missing key at a time.
- **`ConsoleEmailSender` logs the whole body, login links included, only for recipients on
  reserved test domains.** Every other recipient gets a line without a body. The domain set
  is fixed in code and must never become configurable.
- `Email:Provider` accepts `Console` and `Scaleway` (HTTPS API, no SDK, no SMTP). Any other
  value throws. The Scaleway client has no retry handler on purpose: a retry could send twice.
- `ReverseProxy:HttpsEnabled` stays `false`. Next reaches the API over internal HTTP, so
  `true` would redirect every internal call and break the app. Caddy owns HSTS.
