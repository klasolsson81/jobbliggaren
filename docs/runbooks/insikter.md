# The job market figures on /insikter (#2485, ADR 0212)

The Api counts the figures when it starts, when a week has closed (Monday 00:00 in Sweden) and daily at 04:10 UTC. It
holds them in memory. Nothing is stored, and there is nothing to back up or migrate.

| Address | Answer |
|---|---|
| `GET /api/v1/insights/job-market` | the figures as JSON |
| `GET /api/v1/insights/job-market/csv/new-ads-by-week` | new ads per week |
| `GET /api/v1/insights/job-market/csv/new-ads-by-region-and-week` | new ads per län and week |
| `GET /api/v1/insights/job-market/csv/new-ads-by-region-and-occupation-group` | new ads per occupation group, in the country and per län |
| `GET /api/v1/insights/job-market/csv/remote-share-by-week` | the share of remote ads per week |

## How the figures are defined

- **New ads:** ads imported from Platsbanken, by the week they were published, whatever happened to them later.
- **Week:** a complete ISO week between Swedish midnights. The newest 12 are shown.
- **Period:** a fixed block of four weeks, counted from Monday 2026-11-23. The figures show the newest block that has closed,
  so they change every fourth week and can end up to three weeks before the newest week. Never move that Monday (ADR 0212).
- **Remote:** the ad is marked as remote in our table. Share = remote ads / all new ads in the week, one decimal.
- **"färre än 10":** the count is 0 to 9. **"visas inte":** it is 10 or more, but would reveal a smaller one.

## Counting them again

`insikter-counts.sql` counts every figure straight from the table. `JobMarketPublicationReadTests` runs the same file and
compares it with what the Api publishes.

```bash
ssh -o BatchMode=yes jp-vps 'sudo -n docker exec -i jobbliggaren-postgres psql -U postgres -d jobbliggaren -tA -F " | " -q -v ON_ERROR_STOP=1' \
  < docs/runbooks/insikter-counts.sql 2>/dev/null
```

Each line is `figur | vecka | lan | yrkesgrupp | antal`. The query is read-only.

- A number on the page or in a file must be the number here. A difference of a few ads means that the table changed after the
  figures were counted (`computedAt`): the source imported late or corrected an ad.
- "färre än 10" is the same in both.
- **The query does not withhold anything.** Where the page says "visas inte" it prints the number. So its output is not for
  publishing, in an issue or a PR either. Write down that the figures agree, not the numbers that differ.

## When the page has no figures

The address answers 503 with `Retry-After` when nothing is published. That is normal for the first moments after a release.
If it lasts, look in the Api's log:

| Event | Meaning |
|---|---|
| 5911 | figures were published |
| 5912 | the taxonomy table was empty when the Api read it. The taxonomy is read once per process: check the seeding, then restart the Api |
| 6402 | a count failed, with the type of the error. It is tried again after five minutes. `SmallCountExposedException` means that no publication of these counts keeps the floor, so nothing new is published. It takes an almost empty table, so look at the import first |

After eight days without a successful count, the last figures are no longer served.
