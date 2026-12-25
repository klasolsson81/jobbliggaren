-- Issue 1871: what the Title dimension would say if the matcher read each account's CV role.
-- Aggregate output only: no ad text, no role text, no account record leaves the database.
-- `to_tsvector('swedish', ...)` stands in for LocalTextAnalyzer, which reproduces its word
-- tokens. PostgreSQL also emits the parts of a hyphenated word, so it finds an overlap a little
-- more often than the product would.
BEGIN TRANSACTION READ ONLY;
SET LOCAL statement_timeout = '90s';

-- 1. Which accounts have a CV role to compare, and whether a primary CV is set.
WITH live AS (
  SELECT r.id, r.job_seeker_id, r.created_at, r.updated_at, r.latest_role
  FROM resumes r
  WHERE r.deleted_at IS NULL
),
newest AS (
  SELECT DISTINCT ON (job_seeker_id) job_seeker_id, id, latest_role
  FROM live
  ORDER BY job_seeker_id, created_at DESC
),
last_touched AS (
  SELECT DISTINCT ON (job_seeker_id) job_seeker_id, id
  FROM live
  ORDER BY job_seeker_id, updated_at DESC
)
SELECT '1a accounts' AS observation, count(*)::text AS n FROM job_seekers
UNION ALL SELECT '1b primary CV set', count(*)::text FROM job_seekers WHERE primary_resume_id IS NOT NULL
UNION ALL SELECT '1c with a saved CV', count(*)::text FROM newest
UNION ALL SELECT '1d with two or more saved CVs', count(*)::text
  FROM (SELECT job_seeker_id FROM live GROUP BY job_seeker_id HAVING count(*) > 1) multi
UNION ALL SELECT '1e newest CV has a role', count(*)::text FROM newest WHERE coalesce(latest_role, '') <> ''
UNION ALL SELECT '1f newest CV is not the last touched', count(*)::text
  FROM newest n JOIN last_touched t USING (job_seeker_id) WHERE n.id <> t.id
ORDER BY 1;

-- 2. The verdict for every pair of (account with a role, active ad in an occupation group the
--    account has stated). "Today's rule" is MatchScorer.ScoreTitle: Match when every word of the
--    ad's title is in the role. "Role-side rule" is the same overlap read from the other side:
--    Match when every word of the role is in the ad's title.
WITH newest AS (
  SELECT DISTINCT ON (r.job_seeker_id) r.job_seeker_id, r.latest_role
  FROM resumes r
  WHERE r.deleted_at IS NULL
  ORDER BY r.job_seeker_id, r.created_at DESC
),
seeker AS (
  SELECT js.id,
         tsvector_to_array(to_tsvector('swedish', n.latest_role)) AS cv,
         ARRAY(SELECT jsonb_array_elements_text(js.match_preferences -> 'PreferredOccupationGroups')) AS groups
  FROM job_seekers js
  JOIN newest n ON n.job_seeker_id = js.id
  WHERE coalesce(n.latest_role, '') <> ''
),
pairs AS (
  SELECT s.id AS seeker_id, s.cv, tsvector_to_array(to_tsvector('swedish', a.title)) AS ad
  FROM seeker s
  JOIN job_ads a ON a.status = 'Active' AND a.occupation_group_concept_id = ANY (s.groups)
  WHERE cardinality(s.groups) > 0
),
verdicts AS (
  SELECT seeker_id,
         CASE WHEN cardinality(cv) = 0 OR cardinality(ad) = 0 THEN 'NotAssessed'
              WHEN NOT (ad && cv) THEN 'NoMatch'
              WHEN ad <@ cv THEN 'Match'
              ELSE 'Partial' END AS today,
         CASE WHEN cardinality(cv) = 0 OR cardinality(ad) = 0 THEN 'NotAssessed'
              WHEN NOT (ad && cv) THEN 'NoMatch'
              WHEN cv <@ ad THEN 'Match'
              ELSE 'Partial' END AS role_side
  FROM pairs
),
per_seeker AS (
  SELECT seeker_id,
         avg((today = 'NoMatch')::int) AS no_match_share,
         bool_or(today <> 'NoMatch') AS any_overlap
  FROM verdicts
  GROUP BY seeker_id
)
SELECT '2a accounts with a role and a stated occupation' AS observation, count(*)::text AS n FROM per_seeker
UNION ALL SELECT '2b pairs', count(*)::text FROM verdicts
UNION ALL SELECT '2c today''s rule: ' || today, count(*)::text FROM verdicts GROUP BY today
UNION ALL SELECT '2d role-side rule: ' || role_side, count(*)::text FROM verdicts GROUP BY role_side
UNION ALL SELECT '2e accounts with NoMatch on half or more of their ads', count(*)::text
  FROM per_seeker WHERE no_match_share >= 0.5
UNION ALL SELECT '2f accounts with NoMatch on nine in ten or more', count(*)::text
  FROM per_seeker WHERE no_match_share >= 0.9
UNION ALL SELECT '2g accounts with no overlap on any ad', count(*)::text
  FROM per_seeker WHERE NOT any_overlap
ORDER BY 1;

COMMIT;
