-- Admin panel: drag a daily question to another date and the questions in
-- between shift one day to make room, so they keep their order and every day
-- keeps one question.
--
--   Dec 10 -> Dec 3:  Dec 3-9 move to Dec 4-10, the dragged one runs Dec 3
--   Dec 3 -> Dec 10:  Dec 4-10 move to Dec 3-9, the dragged one runs Dec 10
--
-- Only upcoming days move: today's question is live and earlier ones are
-- history. "Today" is the app's game day (UTC-7, see currentChallengeDate in
-- the app and DisplayTime in the panel). The whole row moves (answers, fun
-- fact, photo, comments and plays keep pointing at its id). Called with the
-- service role by the panel only.
begin;

create or replace function public.admin_move_daily_game(
  p_game text,          -- 'trivia', 'photoGuess' or 'raceWord'
  p_division_id bigint,
  p_from date,
  p_to date
)
returns integer         -- how many questions changed date
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_table text := case p_game
    when 'trivia' then 'trivia_daily'
    when 'photoGuess' then 'photoguess_daily'
    when 'raceWord' then 'raceword_daily'
  end;
  v_today date := ((pg_catalog.now() at time zone 'utc') - interval '7 hours')::date;
  v_ids bigint[];
  v_moved bigint;
  v_shifted integer;
begin
  if v_table is null then
    raise exception 'Unknown game %', p_game using errcode = '22023';
  end if;
  if p_from is null or p_to is null then
    raise exception 'Choose both dates' using errcode = '22023';
  end if;
  if p_from = p_to then
    return 0;
  end if;
  if p_from <= v_today or p_to <= v_today then
    raise exception 'Only upcoming days can be moved: today''s question is live and earlier ones are history'
      using errcode = '22023';
  end if;

  -- Lock every row this move touches, so two moves can't interleave
  execute pg_catalog.format(
    'select array_agg(id order by id) from (select id from public.%I
       where division_id = $1 and game_date between $2 and $3 for update) x',
    v_table)
    into v_ids
    using p_division_id, least(p_from, p_to), greatest(p_from, p_to);

  execute pg_catalog.format(
    'select array_agg(id order by id) from public.%I where division_id = $1 and game_date = $2',
    v_table)
    into v_ids
    using p_division_id, p_from;
  if v_ids is null then
    raise exception 'There is no question on % to move', p_from using errcode = '22023';
  end if;
  if pg_catalog.array_length(v_ids, 1) > 1 then
    raise exception '% has % questions. Remove the extra one before moving it',
      p_from, pg_catalog.array_length(v_ids, 1) using errcode = '22023';
  end if;
  v_moved := v_ids[1];

  if p_to < p_from then
    -- Moving earlier: the days from the target up to the old date go one day later
    execute pg_catalog.format(
      'update public.%I set game_date = game_date + 1
        where division_id = $1 and game_date >= $2 and game_date < $3 and id <> $4',
      v_table)
      using p_division_id, p_to, p_from, v_moved;
  else
    -- Moving later: the days after the old date up to the target go one day earlier
    execute pg_catalog.format(
      'update public.%I set game_date = game_date - 1
        where division_id = $1 and game_date > $2 and game_date <= $3 and id <> $4',
      v_table)
      using p_division_id, p_from, p_to, v_moved;
  end if;
  get diagnostics v_shifted = row_count;

  execute pg_catalog.format('update public.%I set game_date = $1 where id = $2', v_table)
    using p_to, v_moved;

  return v_shifted + 1;
end;
$$;

revoke all on function public.admin_move_daily_game(text, bigint, date, date) from public, anon, authenticated;
grant execute on function public.admin_move_daily_game(text, bigint, date, date) to service_role;

commit;
