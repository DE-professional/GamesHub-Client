# Handoff: Price Is Nice serves three games a day (server side)

For a Claude instance working in the GamesHub **server** repository. The Unity client has been changed
so that a day of Price Is Nice is **three Steam games in a row** instead of one. Your job is to make
`GET /games/price-is-nice/puzzle` pick, store and serve three games per date. This file is
self-contained: everything you need from the Unity repository is described here.

Written December 8, 2026. The client side is done but not yet merged. It can't be played until this
server change is in.

Before writing code, read the server's existing Price Is Nice code and its design doc:
`docs/price-is-nice-puzzle.md`, the puzzle route (`GET /games/:slug/puzzle`), `price-is-nice.ts`
(find, or pick and store once per date, plus the look-ahead), `src/puzzles/steam.ts` and the Prisma
model for `price_is_nice_puzzles`. Keep their patterns: the
single in-flight pick per date, the unique-index race handling, the 60 s failure cooldown, the zod
validation and the caching header. This change extends the existing design, it doesn't replace it.
The descriptions of the server below come from that design doc, not from reading the server code,
so check them against the code.

## 1. What the game does now (for context)

- The player guesses higher or lower on three games, one after another, in the order the server
  sends them.
- **Shared guesses:** three wrong guesses are allowed across all three games together, not per game.
- **Between games:** a correct guess on game 1 or 2 shows that game's real price and a "Next game"
  button.
- **End of the day:** running out of guesses ends the day. The player keeps partial credit for the
  games already solved.
- **Same games for everyone:** every player must get the same three games, in the same order, for a
  date. That's the whole reason the server picks them.

## 2. Required: the response shape

`GET /games/price-is-nice/puzzle?puzzleDate=YYYY-MM-DD` must return a `puzzles` array of exactly
three games, **in play order**. Each entry has the same shape as today's single `puzzle` object:

```json
{
  "puzzles": [
    {
      "puzzleDate": "2026-12-08",
      "steamAppId": 620,
      "name": "Portal 2",
      "shortDescription": "The \"Perpetual Testing Initiative\" has been expanded...",
      "price": { "cents": 999, "formatted": "$9.99" },
      "screenshots": ["https://shared.akamai.steamstatic.com/.../ss_....1920x1080.jpg?t=..."]
    },
    { "...": "game 2, same shape" },
    { "...": "game 3, same shape" }
  ],
  "puzzle": { "...": "same object as puzzles[0]; see section 3" }
}
```

What the new client checks. It rejects the whole response (and shows "Couldn't load today's games")
if any of these fail:

- `puzzles` is present and has **at least 3** entries. The client uses the first 3 and ignores any
  others, but send exactly 3.
- Each of the first 3 entries has a non-empty `name`, a `price` object, and `price.cents > 0`.
- `screenshots` may be empty, but there should be at least one, as today. The client downloads up
  to 4 per game.
- The order of `puzzles` is the play order. It must be stable: the same date always returns the
  same three games in the same order.

The client parses JSON with Unity's `JsonUtility`: unknown fields are ignored, and missing fields
become defaults (null or 0). Keep the field names exactly as above (camelCase).

Everything else about the endpoint stays as it is:

- **No login:** guests play too.
- **Errors:** the same codes in the same check order (`invalid_slug`, `invalid_puzzle_date`,
  `puzzle_date_closed`, `game_not_found`, `puzzle_not_served`, `puzzle_unavailable`).
- **Date window:** the same as today.
- **Caching:** `Cache-Control: public, max-age=300` and `Vary: Origin`.

The client treats `503 puzzle_unavailable` (and network errors) as "retry": up to 3 attempts, 3 s
apart, with a 15 s timeout per request. A first pick of three games must still fit within that. See
section 5.

## 3. Strongly recommended: keep `puzzle` for older builds

Builds already released read only `puzzle` (a single object). Keep sending `"puzzle"` equal to
`puzzles[0]` alongside `puzzles` until those builds are gone, so they keep working with one game.
The new client ignores `puzzle`. It only uses it to log a clearer warning if `puzzles` is missing.

## 4. Storage

Today `price_is_nice_puzzles` has one row per date, with `puzzle_date` unique. Suggested change (adjust
it to fit the code):

- **New column:** `round` (TINYINT UNSIGNED, 0–2): the game's position in the day, 0 being the
  first played.
- **Unique key:** replace the unique index on `puzzle_date` with one on `(puzzle_date, round)`.
  Also add a unique index on `(puzzle_date, steam_app_id)`, so a date can't repeat a game.
- **Migration:** existing rows become `round = 0`. **Don't re-pick dates that already have a game:**
  for a date with fewer than 3 rows, pick only the missing rounds. That way, if today was already
  played, its game stays game 1 for everyone.
- **Write-once:** rows are still written once and never changed.
- **Race handling:** the P2002 handling (insert, and on a unique violation read and serve the row
  that won) now applies per `(puzzle_date, round)`. An alternative is to insert all missing rounds
  in one transaction and, on a conflict, re-read the date. Either is fine, as long as concurrent
  requests, including from other processes, all end up serving the same three rows.
- **Serving:** read the rows ordered by `round` and send them in that order.

## 5. Picking

- **Three different games:** run the existing selection rules (listing exists, not NSFW, priced in
  USD with `final > 0`, has screenshots, name length) for each missing round. Skip app ids already
  chosen for that date, both stored and picked in this run.
- **Candidate budget:** today a pick tries up to 60 random candidates. Make it up to 60 per game
  needed (up to 180 for a fresh date), or one shared budget, as long as three are normally found.
  Fetching the candidates' `appdetails` with limited concurrency, for example 3–5 at a time, keeps a
  fresh pick within the client's retry window. Today's measured times are about 12 s for the first
  pick after a server start (mostly the app list download) and 0.5–3 s for later picks.
- **All or nothing per request:** if fewer than the needed number of games can be found, don't serve
  a partial day. Answer `503 puzzle_unavailable` as today, with the 60 s cooldown.
  - Storing the games that were found is fine: the next attempt only needs the rest.
- **Look-ahead:** serving today's puzzle should still start tomorrow's pick in the background, now
  picking all three games.
- **Single in-flight pick per date** in a process stays as it is.

## 6. Scores: no server change expected

The client's Price Is Nice score formula changed, and its `formulaVersion` goes from **1 to 2**:

```
score = 5000 × (solved / 3) × (1 + guessesLeft / 3) × 90 / (90 + seconds)
solved = 0  →  score 0 (a loss)
```

- **Range:** the maximum is still 10,000. Any day with at least one game solved scores at least 1.
- **Already supported:** the server accepts any `formulaVersion` from 1 to 65,535, and `MAX_SCORE`
  is 1,000,000, so submission needs no change. Check that, and that nothing on the server assumes
  Price Is Nice is version 1.
- **Leaderboards:** they return `formulaVersion` per game. Check where the server gets the "current
  version" it reports. If it's the highest submitted version, or something stored per game, make
  sure it switches to 2, since the client shows only scores with its current version.

## 7. Release order

The **server must go first**. The new client can't load a day from a server that sends only
`puzzle`. With `puzzle` kept (section 3), older clients keep working after the server update.

## 8. Docs to update in the server repo

- `docs/price-is-nice-puzzle.md`: storage, picking, the API example and response, and the
  verification notes.
- `README.md`: the puzzle endpoint's response example.
- `PROJECT_CONTEXT.md`: add a numbered decision for "three games per day, shared guesses", recording
  - keeping `puzzle` for older builds,
  - picking only missing rounds so existing dates keep their game,
  - formula version 2 on the client.
- `DEV_COMMANDS.md`: re-picking a day now deletes all rounds:
  `DELETE FROM price_is_nice_puzzles WHERE puzzle_date = 'YYYY-MM-DD';`

## 9. Verification checklist

Against a local server, with the existing `puzzle` dev helper:

- **Fresh date:** the first request returns `200` with 3 distinct `steamAppId`s and `puzzle` equal to
  `puzzles[0]`.
  - Repeated requests return the same three, in the same order.
  - Three rows are stored, with `round` 0, 1 and 2.
- **Existing single-game date:** a date with only a round-0 row (as left by the migration) keeps
  that game as `puzzles[0]`, adds two more, and returns 3.
- **Concurrency:** after deleting today's rows, five simultaneous requests all return the same three
  games, and exactly three rows are stored.
- **Look-ahead:** after serving today, tomorrow's three rows appear.
- **Unchanged error cases:**
  - missing, invalid or repeated `puzzleDate` → `400 invalid_puzzle_date`;
  - tomorrow → `400 puzzle_date_closed`;
  - `sudoku` → `404 puzzle_not_served`;
  - an empty `STEAM_API_KEY` on a date with no rows → `503 puzzle_unavailable`.
- **Timing:** time a fresh three-game pick after a server restart. Report it if it's anywhere near
  the client's 15 s timeout (the client retries 3 times, 3 s apart).
- **Scores:** a `formulaVersion: 2` Price Is Nice score submits with `201` and shows up on the daily
  board.

## 10. Report back

When done, say:

- the final response shape, if it differs from section 2 in any way;
- whether `puzzle` is kept, and until when;
- the measured fresh-pick time;
- anything about score versions that needed changing.

The Unity side, `Assets/Util/PuzzleService.cs` and `Assets/PriceIsNice/PriceIsNiceLoader.cs`, may
need a matching tweak.
