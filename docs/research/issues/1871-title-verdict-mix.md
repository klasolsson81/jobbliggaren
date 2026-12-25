# What the Title dimension would say — #1871

Issue 1871 reports that the Title dimension is never assessed, because the matcher reads the
CV role only through `JobSeeker.PrimaryResumeId` and no web path sets one. Before making the
role reachable, two measurements asked what the row would then tell a user. Both are dated
observations, not live constants.

## 1. Production: real roles against ads in each account's own occupation

Measured 2026-12-24 with `1871-measure-title-verdict.sql`, an aggregate-only READ ONLY
transaction. It returns counts and nothing else: no ad text, no role text, no account record.

| Observation | Count |
|---|---:|
| Accounts | 162 |
| Primary CV set | 0 |
| Accounts with a saved CV | 85 |
| Accounts with two or more saved CVs | 18 |
| Newest saved CV has a role | 73 |
| Newest saved CV is not the last touched one | 0 |
| Accounts with a role and a stated occupation | 63 |

Every one of those 63 accounts was paired with every active ad in an occupation group the
account has stated: 80,333 pairs.

| Verdict | Today's rule | Role-side rule |
|---|---:|---:|
| Match | 145 (0.2%) | 784 (1.0%) |
| Partial | 3,859 (4.8%) | 3,220 (4.0%) |
| NoMatch | 76,329 (95.0%) | 76,329 (95.0%) |

Today's rule is `MatchScorer.ScoreTitle`: Match when every word of the ad's title is in the
role. The role-side rule reads the same overlap from the other side: Match when every word of
the role is in the ad's title. Both share the NoMatch count, because NoMatch means no word in
common.

Per account, under today's rule: all 63 would get NoMatch on at least half of the ads in their
own occupation, 47 on nine in ten or more, and 15 would not share a word with any of them.

`to_tsvector('swedish', ...)` stands in for `LocalTextAnalyzer`, which reproduces its word
tokens. PostgreSQL also emits the parts of a hyphenated word, so it finds an overlap a little
more often than the product would. The true NoMatch share is therefore not lower than 95%.

Reproduce from the repository root (configured read-only SSH alias):

    Get-Content docs/research/issues/1871-measure-title-verdict.sql |
        ssh -o BatchMode=yes -o ConnectTimeout=15 jp-vps 'sudo -n docker exec -i jobbliggaren-postgres psql -X -v ON_ERROR_STOP=1 -tA -U postgres -d jobbliggaren'

## 2. The product's own analyzer against 2,000 public ads

Measured 2026-12-24. The first 2,000 hits of the public JobTech search
(`https://jobsearch.api.jobtechdev.se/search`, 607 distinct occupation names) were scored with
the product's `LocalTextAnalyzer` and `SnowballStemmer` and the verdict rule of
`MatchScorer.ScoreTitle`, in a temporary test that is not part of the repository. The role was
set to the best case: exactly the occupation name the ad itself carries.

| Role | Match | Partial | NoMatch |
|---|---:|---:|---:|
| The ad's own occupation name | 100 (5.0%) | 873 (43.6%) | 1,027 (51.4%) |
| The first word of that name | 89 (4.5%) | 805 (40.2%) | 1,106 (55.3%) |
| The ad's own occupation group | 55 (2.8%) | 555 (27.8%) | 1,390 (69.5%) |

A headline holds a median of four words after stop-word removal. Match needs all of them in
the role, so a place or an employer in the headline turns a full agreement into Partial
(`Lagerchef` against `Lagerchef till verksamhet i Linköping`). Compounds are not split and
synonyms are not known, so `Städare` against `Lokalvårdare` and `Företagssäljare` against
`Erfaren B2B-säljare` are NoMatch.

## Reading

A role that is exactly the ad's occupation name still gets NoMatch on half of the ads. Real
roles against the occupations their owners stated get NoMatch on 95%. The job card draws
Partial and NoMatch in the warning tone (ADR 0076, Amendment 2026-10-03 (b)), so making the
role reachable would put a warning row on about 19 of 20 ads in a user's own occupation, for a
dimension that never moves the grade.

## Decision

Klas, 2026-12-24: "Ta bort Titel". The dimension is retired and matching reads no CV
(ADR 0076, amendment 2026-12-24).
