---
paths:
  - "deploy/**"
  - ".github/**"
  - "infra/**"
  - "docker-compose.yml"
  - "docs/runbooks/vps-*.md"
---

# Deploy, CI and infrastructure

## 6. From merge to production

- A merge reaches the box, which is production, in two steps: `release-images.yml` builds
  `main`, and the box applies the release on its own timer. The build has no push trigger and
  its schedule is unreliable: dispatch it (`docs/runbooks/parallel-sessions.md` §8.1).
- **A file the box reads from its git checkout is in no image:** the compose file and the
  systemd units. The box refuses a release whose compose file differs, until its checkout is
  advanced (`docs/runbooks/vps-deploy-stack.md` §3b). Identity migrations are §3c.
- `git pull` on the box is therefore a deploy: the timer then applies what it held back.
- No advance passes a Redis ACL change before the escrow step with Klas in that runbook.
- `automerge` and `agents-done` are explained in the header of `label-automerge.yml`. The
  only required check is `ci`.
- **Reading the box (§9.2).** Fine: the journals of the box's own units (`jobbliggaren-*`),
  health, sizes, schema, counts, image and migration ids. Container logs, Seq and the log
  archive can carry personal data, so print a count or a line known to hold none. Never a
  row from an account table, `audit_log` or `hangfire`, a Redis key or a backup dump.
- Never print `.env` or a container's environment. Read one non-secret key by name.
- A recruiter in `job_ads` and a sole trader in `company_register` are people too: counts
  only, no rows. A count per employer can point at one person.

## 11. Configuration that looks wrong and is not

- `ReverseProxy:HttpsEnabled` stays `false`. `true` redirects every internal call from Next
  to the API. Caddy sends HSTS (ADR 0050).
- `ForwardedHeaders:KnownNetworks` is empty in `appsettings.Production.json` on purpose. The
  compose file injects it, and the API refuses to start without it.
- `infra/terraform/` records the AWS stack that has been torn down. It is not live
  configuration, so do not repair it.
- A new compose service gets its own network to each peer, as `api-postgres` does.
- A `*_FILE` variable in the compose file is a path inside the container, not on the box.
- Shell scripts keep LF endings, and `deploy/systemd/*.sh` keep their executable bit in the
  index. The development database is on port 5435, the test database on 5433.

## Suppressing a vulnerability

Accepting instead of repairing needs `security-auditor` and Klas (ADR 0206). That is: a new
`ignoreGhsas` entry, a lower `--audit-level`, suppressed `NuGetAudit`, a removed or lowered
`overrides` entry, an override key without a version range, or `pnpm/action-setup` above 9,
since pnpm 11 does not read this configuration at all.
