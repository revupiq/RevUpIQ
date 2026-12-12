BEGIN;

-- The admin Analytics page: who played from p_from to p_to (game days, the app's
-- midnight UTC-7 boundary), overall, per division and per game.
--
-- A player "played" a game when they started it (begin_daily_game adds the
-- user_game_plays row) and "finished" it when complete_daily_game recorded the
-- result (daily_game_attempts.completed_at). Rows from before attempts were
-- recorded (October 2026) count as finished. "Completed all three" means
-- finishing Trivia, Photo Guess and RaceWord in the same division on the same day.
--
-- Returns
-- {
--   "users": n, "completed_all": n, "plays": n,
--   "divisions": [{ "division_id", "users", "completed_all",
--                   "games":    { "trivia", "photoGuess", "raceWord" },     -- players
--                   "finished": { "trivia", "photoGuess", "raceWord" } }],  -- finished
--   "days": [{ "day", "users", "completed_all" }]                           -- every day
-- }
-- Counts are distinct players: over a range, a player counts once however many
-- days they played.
CREATE OR REPLACE FUNCTION public.admin_daily_participation(p_from date, p_to date)
RETURNS jsonb
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = ''
AS $$
    WITH plays AS (
        SELECT p.user_id,
               p.division_id,
               p.game_type::text AS game,
               p.played_date AS day,
               (a.user_id IS NULL OR a.completed_at IS NOT NULL) AS finished
        FROM public.user_game_plays p
        LEFT JOIN motormind_game_private.daily_game_attempts a
          ON a.user_id = p.user_id
         AND a.division_id = p.division_id
         AND a.game_daily_id = p.game_daily_id
         AND a.game_type = p.game_type::text
        WHERE p.played_date BETWEEN p_from AND p_to
    ),
    all_three AS (
        SELECT user_id, division_id, day
        FROM plays
        WHERE finished AND game IN ('trivia', 'photoGuess', 'raceWord')
        GROUP BY user_id, division_id, day
        HAVING count(DISTINCT game) = 3
    ),
    per_division AS (
        SELECT x.division_id,
               count(DISTINCT x.user_id) AS users,
               jsonb_build_object(
                   'trivia',     count(DISTINCT x.user_id) FILTER (WHERE x.game = 'trivia'),
                   'photoGuess', count(DISTINCT x.user_id) FILTER (WHERE x.game = 'photoGuess'),
                   'raceWord',   count(DISTINCT x.user_id) FILTER (WHERE x.game = 'raceWord')
               ) AS games,
               jsonb_build_object(
                   'trivia',     count(DISTINCT x.user_id) FILTER (WHERE x.game = 'trivia' AND x.finished),
                   'photoGuess', count(DISTINCT x.user_id) FILTER (WHERE x.game = 'photoGuess' AND x.finished),
                   'raceWord',   count(DISTINCT x.user_id) FILTER (WHERE x.game = 'raceWord' AND x.finished)
               ) AS finished
        FROM plays x
        GROUP BY x.division_id
    ),
    per_day AS (
        SELECT d::date AS day,
               (SELECT count(DISTINCT p.user_id) FROM plays p WHERE p.day = d::date) AS users,
               (SELECT count(DISTINCT t.user_id) FROM all_three t WHERE t.day = d::date) AS completed_all
        FROM generate_series(p_from, p_to, interval '1 day') AS d
    )
    SELECT jsonb_build_object(
        'users', (SELECT count(DISTINCT user_id) FROM plays),
        'completed_all', (SELECT count(DISTINCT user_id) FROM all_three),
        'plays', (SELECT count(*) FROM plays),
        'divisions', COALESCE((
            SELECT jsonb_agg(jsonb_build_object(
                       'division_id', pd.division_id,
                       'users', pd.users,
                       'completed_all', (SELECT count(DISTINCT t.user_id) FROM all_three t
                                         WHERE t.division_id = pd.division_id),
                       'games', pd.games,
                       'finished', pd.finished)
                   ORDER BY pd.users DESC, pd.division_id)
            FROM per_division pd), '[]'::jsonb),
        'days', COALESCE((
            SELECT jsonb_agg(jsonb_build_object(
                       'day', pdy.day,
                       'users', pdy.users,
                       'completed_all', pdy.completed_all)
                   ORDER BY pdy.day)
            FROM per_day pdy), '[]'::jsonb)
    );
$$;

REVOKE ALL ON FUNCTION public.admin_daily_participation(date, date)
    FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.admin_daily_participation(date, date)
    TO service_role;

COMMIT;
