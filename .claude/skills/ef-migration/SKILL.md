---
name: ef-migration
description: Create, review or apply an EF Core migration for Jobbliggaren's PostgreSQL database. Use when an entity, a DbContext configuration, a column, an index or a table changes, or when a migration has to be reviewed, scripted or applied. Triggers on migration, dotnet ef, schema change, new table, new column, index, backfill, snapshot conflict.
---

# EF migration

## Before

- **One migration owner at a time** (CLAUDE.md §6.5). Check that no open PR carries a
  migration, and start from a fresh `origin/main`. The snapshot file cannot be merged.
- There are two contexts, each with its own history: `AppDbContext`
  (`Persistence/Migrations`) and `AppIdentityDbContext` (`Identity/Migrations`, schema
  `identity`).
- **A migration that drops, narrows or rewrites data needs Klas's yes before the merge**
  (§12). So does any backfill that changes existing production rows. One that only adds does
  not.

## Create

```bash
dotnet ef migrations add <VerbNoun> --context AppDbContext \
  --project src/Jobbliggaren.Infrastructure --startup-project src/Jobbliggaren.Api \
  -o Persistence/Migrations
dotnet ef migrations script <Previous> <VerbNoun> --context AppDbContext \
  --project src/Jobbliggaren.Infrastructure --startup-project src/Jobbliggaren.Api
```

Read the generated file and the SQL. A rename comes out as drop and create: change it to
`RenameColumn` or `RenameTable` by hand.

The merge goes straight to production, and the old version may run against the new schema for
a moment. Add first, and remove in a later release.

## Rules

- Configuration goes in `IEntityTypeConfiguration<T>`. Raw SQL only for what EF cannot
  express: partial, functional and trigram indexes.
- Names in `snake_case`: `ix_<table>_<columns>`, `uq_`, `fk_`, `ck_`. Time is
  `timestamp with time zone`.
- Personal data: decide retention and soft delete (`deleted_at` with a query filter), and
  make sure `AccountHardDeleter` reaches it. `ErasureCascadeRegistry` is the recruiter's path.
- Concurrency uses the system column `xmin` as a token. Never add a `row_version` column.
- `NOT NULL` on a table with rows needs a default or a backfill first.
- Computed columns: `HasComputedColumnSql(..., stored: true)`. Written as raw SQL, the model
  does not know, and every insert fails with 428C9.
- **Not in a migration:** `CREATE EXTENSION` (the app role may not, so the deploy fails; it
  runs in `Jobbliggaren.Migrate`'s `ensure-extensions`) and `ANALYZE` (it belongs to the job
  that loads the table, §3.6).
- **`CREATE INDEX CONCURRENTLY`** only when the build would lock a large table for long. It
  needs `suppressTransaction: true`, otherwise 25001. An aborted build leaves an INVALID
  index that `IF NOT EXISTS` skips: drop it before running again.
- JSONB with `OwnsOne(...).ToJson()` is not for columns you filter on.

## Encrypted columns

Encrypted in the application with the user's key, never in the database. No `HasMaxLength`
and no index on the value. Three forms:

- **A:** text column in place, registered in `EncryptedFieldRegistry`.
- **B:** text shadow column for an ignored value object, through the interceptor pair.
- **C:** `bytea` sealed at construction with `IBinaryFieldSealer`, never read by the model.

B and C are not found automatically. Add the column to `ErasureCascadeRegistry` **and** by
hand to `ErasureCascadeRegistryTests`, or the test stays green while erasure misses it.

## After

- Run the integration tests: Testcontainers applies the migration to an empty database.
- Locally nothing is applied by itself: `dotnet ef database update --context <Context>`, from
  the session that owns the local stack. Never `database drop`.
- An Identity migration needs its own step in production: `vps-deploy-stack.md` §3c.
