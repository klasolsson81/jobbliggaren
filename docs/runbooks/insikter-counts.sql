-- The public job market figures on /insikter (#2485, ADR 0212), counted again straight from the database.
--
-- How to run it and how to read it: docs/runbooks/insikter.md.
--
-- It prints figur | vecka | lan | yrkesgrupp | antal. A count under ten is printed as "färre än 10", never as a number.
-- It does NOT withhold the larger counts that the page shows as "visas inte", so its output is not for publishing.
-- The period is the newest closed block of four weeks counted from Monday 2026-11-23 (InsightWeeks.PeriodAnchor).
-- JobMarketPublicationReadTests runs this file over its own ads and compares it with what the Api publishes.
BEGIN TRANSACTION READ ONLY;
WITH week AS (
  SELECT to_char(monday, 'IYYY"-W"IW') AS vecka,
         n - weeks_after BETWEEN 1 AND 4 AS in_period,
         monday AT TIME ZONE 'Europe/Stockholm' AS starts,
         (monday + interval '7 days') AT TIME ZONE 'Europe/Stockholm' AS ends
  FROM (
    SELECT n,
           this_monday - n * interval '7 days' AS monday,
           (this_monday::date - DATE '2026-11-23') / 7 % 4 AS weeks_after
    FROM generate_series(1, 12) AS n,
         date_trunc('week', now() AT TIME ZONE 'Europe/Stockholm') AS this_monday
  ) AS mondays
),
region AS (
  SELECT concept_id, label FROM taxonomy_concepts WHERE kind = 'Region'
  UNION ALL SELECT '-', 'Inget län angivet'
),
ad AS (
  SELECT w.vecka, w.in_period, j.remote, coalesce(l.label, 'Inget län angivet') AS lan, g.label AS yrkesgrupp
  FROM job_ads j
  JOIN week w ON j.published_at >= w.starts AND j.published_at < w.ends
  LEFT JOIN taxonomy_concepts l ON l.concept_id = j.region_concept_id AND l.kind = 'Region'
  LEFT JOIN taxonomy_concepts g ON g.concept_id = j.occupation_group_concept_id AND g.kind = 'OccupationGroup'
  WHERE j.external_id IS NOT NULL
    AND j.external_source = 'Platsbanken'
),
counted AS (
  SELECT 1 AS del, 'nya annonser' AS figur, w.vecka, 'Hela landet' AS lan, '' AS yrkesgrupp, count(a.vecka) AS n
  FROM week w LEFT JOIN ad a ON a.vecka = w.vecka GROUP BY w.vecka
  UNION ALL
  SELECT 2, 'distansannonser', w.vecka, 'Hela landet', '', count(a.vecka)
  FROM week w LEFT JOIN ad a ON a.vecka = w.vecka AND a.remote GROUP BY w.vecka
  UNION ALL
  SELECT 3, 'nya annonser', w.vecka, r.label, '', count(a.vecka)
  FROM week w CROSS JOIN region r LEFT JOIN ad a ON a.vecka = w.vecka AND a.lan = r.label GROUP BY w.vecka, r.label
  UNION ALL
  SELECT 4, 'nya annonser', 'perioden', 'Hela landet', '', count(*) FROM ad WHERE in_period
  UNION ALL
  SELECT 5, 'distansannonser', 'perioden', 'Hela landet', '', count(*) FROM ad WHERE in_period AND remote
  UNION ALL
  SELECT 6, 'nya annonser', 'perioden', r.label, '', count(a.vecka)
  FROM region r LEFT JOIN ad a ON a.in_period AND a.lan = r.label GROUP BY r.label
  UNION ALL
  SELECT 7, 'nya annonser', 'perioden', 'Hela landet', yrkesgrupp, count(*)
  FROM ad WHERE in_period AND yrkesgrupp IS NOT NULL GROUP BY yrkesgrupp
  UNION ALL
  SELECT 8, 'nya annonser', 'perioden', lan, yrkesgrupp, count(*)
  FROM ad WHERE in_period AND yrkesgrupp IS NOT NULL AND lan <> 'Inget län angivet' GROUP BY lan, yrkesgrupp
)
SELECT figur, vecka, lan, yrkesgrupp, CASE WHEN n < 10 THEN 'färre än 10' ELSE n::text END AS antal
FROM counted
ORDER BY del, lan, vecka, n DESC, yrkesgrupp;
ROLLBACK;
