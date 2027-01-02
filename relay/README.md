# Corruption leaderboard relay

The online service behind the plugin's Leaderboard page: a Cloudflare Worker with a D1 database. It keeps one entry per character that joined, decides which updates to accept, ranks the entries and serves the list.

It is not part of the plugin build or the release workflow.

## What it stores

For each entry: an identifier (a hash of the character's id, made in the plugin), the shown name and world **or** an alias, prestige, level, the times needed for ranking and the speed limit, the allowance, and the identifier of the install key that owns it. A network address is never stored as it is: the online count, backups and new entries keep a hash of the address and the day, for their per-address limits, and those rows are dropped within a day. Log lines carry only a refusal code or an error message and a route.

When a player leaves, the name, world, alias and key are cleared at once. A nameless record of the standing stays for 30 days so that leaving and joining again doesn't reset the speed limit, then a daily job deletes it.

## Requests

| Request | Signed | Does |
|---|---|---|
| `PUT /v1/entry` | yes | create or update an entry: `{character, name, world, prestige, level, publicKey}` or `{character, alias, prestige, level, publicKey}` (an alias is 3 to 24 characters, words with single spaces) |
| `DELETE /v1/entry` | yes | `{character, publicKey}` |
| `GET /v1/board?character=<id>` | no | top 100, the count, and the rank of `character` when given |
| `GET /v1/search?q=<text>` | no | up to 20 entries whose shown name contains the text (2 to 24 characters), each with its rank |
| `GET /v1/health` | no | `{ok: true}` |

A signed request has the headers `x-board-key-id`, `x-board-timestamp` (seconds) and `x-board-signature` (ECDSA P-256 over SHA-256, raw r and s, base64url). The signed text is `METHOD`, the path, the SHA-256 of the body in hex and the timestamp, joined by new lines. The key id is the SHA-256 of `P-256:<x>:<y>`.

Refusals answer `{"error": code}` with one of `invalid`, `unauthorized`, `taken`, `not_allowed`, `too_fast` (with `retryAfter` seconds), `blocked`, `too_many`.

## The speed limit

Set in `wrangler.toml` as variables, so they change with a redeploy and no code change.

| Variable | Default | Meaning |
|---|---|---|
| `RATE_XP_PER_HOUR` | 12000 | how fast an entry's allowance grows, by the clock |
| `ALLOWANCE_MAX_XP` | 450000 | the most it holds, a little over one prestige |
| `FIRST_RATE_XP_PER_HOUR` | 2500 | cap on a first standing, per hour since `EPOCH` |
| `FIRST_ALLOWANCE_XP` | 36000 | the allowance a new entry starts with, so a fast first session isn't held up |
| `EPOCH` | 2026-11-07 | the plugin's first release |

The relay has its own copy of the level curve in `src/rules.ts` (`100 + 10 * level^1.5`, cap 100). If the plugin's curve in `balance.json` ever changes, change it there too, and update the pinned totals in `test/rules.test.ts` and in the plugin's `BoardScoreTests`.

## How many entries

A character id is whatever the plugin sends and a key costs nothing to make, so two counts keep made-up entries from filling the board: one address can add `ENTRIES_MADE_A_DAY` (5) entries the relay has no record of in a UTC day, counted under a hash of the address and the day like backups are, and one key can hold `ENTRIES_PER_KEY` (40) listed entries. Past either, the answer is `too_many`.

## Who can read the lists

With `LISTS = "members"`, `GET /v1/board`, `/v1/ranked` and `/v1/search` answer only a request signed by a key that holds a listed entry. A read is signed like a write over an empty body (`sha256("")`), with the public key in the headers `x-board-key-x` and `x-board-key-y`. A signed request whose time is more than 5 minutes off is answered `{"error": "clock", "now": <seconds>}`.

The lists answer about an entry (`you`, `yours`) only to the key that owns it, so a character id can't be used to find out the alias someone is listed under.

## Backups

`/v1/backup` keeps a player's backup under the id in the `x-backup-id` header: `PUT` stores the body, `GET` returns `{"data", "updatedAt"}`, `DELETE` removes it. The plugin makes a random backup code on the player's PC; the id is a hash of it and the data is the character's progress and leaderboard key, gzipped and encrypted with AES-256-GCM under a key made from the code. The relay never sees the code and can't read the data. One address can create 5 backups and make 40 writes a day (counted under a hash of the address and the day, dropped the next day), `BACKUP_MAX_COUNT` caps how many are held, and one not stored again for a year is deleted.

## Online count

`PUT /v1/presence` with `{"id": "<32 hex>"}` notes that a plugin session is running and answers `{"online": n}`, the number of sessions seen in the last 15 minutes. The id is random, made new each time the plugin loads, and is tied to no character, key or name. One address counts for at most six sessions, so the number can't be pushed up from one place: the row keeps a hash of the address and the day for that, and nothing else about where it came from. Rows older than a day are dropped by the daily job. This is the one request the plugin makes for players who haven't joined, and it can be switched off in Settings.

## Ranked season

A season is one calendar month in UTC. An update carries the XP inside the level, so the total moves as XP is earned. Each accepted update adds its gain in total XP, divided by the prestige bonus and the level-tier bonus of the standing before it, to the entry's season XP. Every entry has a difficulty (`relaxed`, `normal`, `hard`), and every list, rank and top place is among entries of one difficulty: `?difficulty=` picks it. `SEASON_TIERS` holds the XP thresholds for Acolyte, Devotee, Zealot and Archon; the top `SEASON_TOP` entries past the last threshold are Sovereigns. `GET /v1/ranked?character=` serves the season list. When the month changes, the daily job (and the first update of the new month) moves each entry's XP and place to its last-season columns and starts again at 0.

### Keeping a season fair

The plugin is open source, so the relay can't prove XP was earned. It makes a claimed number pay little and stand out:

- Season XP is given for time played. What an entry can be given fills by the clock at `SEASON_RATE_XP_PER_HOUR` and holds at most `SEASON_BURST_XP` (15 minutes' worth). Both are for normal and are multiplied by 1.5 on relaxed and 0.7 on hard, as the plugin's XP is. So one big update after a long gap counts for a few minutes, not for the gap.
- A day is worth less the longer it gets. `SEASON_DAILY_STEPS` is two amounts: season XP counts in full up to the first, half up to the second, a quarter past it, and not at all past `SEASON_DAILY_XP`. With the shipped numbers a day gives 55,000 at the very most.
- A write in the first ten minutes of a month counts for the month before, since it carries XP earned before midnight.
- Each entry keeps three counts for the season: days it earned on (`season_days`), days it went past the second step (`season_hot`), and updates that earned something (`season_writes`, about one for every five minutes played). See Moderation for the query.

## Working on it

```
npm install
npm test
npm run db:migrate:local
npm run dev
```

`npm run dev` serves on `http://127.0.0.1:8787`. A Debug build of the plugin uses that address when the environment variable `CORRUPTION_BOARD_URL` is set to it before the game starts.

## Deploying

```
npx wrangler login
npx wrangler d1 create corruption-board
```

Put the `database_id` it prints into `[[env.production.d1_databases]]` in `wrangler.toml`, then:

```
npm run db:migrate:production
npm run deploy:production
```

The deploy prints the public address. Check it with `curl https://<address>/v1/board`, which answers `{"entries":[],"total":0}` on a new database. That address goes into the plugin as `BoardService.ProductionUrl`.

## Moderation

Nothing administrative is reachable over HTTP. These run against production; replace `--remote --env production` with `--local --env local` to try them on the local database.

The newest entries:

```
npx wrangler d1 execute DB --remote --env production --command "SELECT character, name, world, alias, prestige, level, datetime(updated_at, 'unixepoch') AS updated, owner_key FROM entries WHERE deleted_at IS NULL ORDER BY updated_at DESC LIMIT 30"
```

The highest entries at prestige 1 or more, with when each reached its standing. A fake usually shows as a high standing reached on the day it joined:

```
npx wrangler d1 execute DB --remote --env production --command "SELECT character, name, world, alias, prestige, level, datetime(reached_at, 'unixepoch') AS reached, owner_key FROM entries WHERE deleted_at IS NULL AND prestige >= 1 ORDER BY total_xp DESC LIMIT 30"
```

The top of this season on one difficulty, with how each total came about. Look at these before the month ends, above all the ten Sovereign places. Someone who is past the second daily step on most of their days, or whose hours a day (`season_writes / 12 / season_days`) aren't believable, is claiming XP, not earning it:

```
npx wrangler d1 execute DB --remote --env production --command "SELECT character, coalesce(alias, name || '@' || world) AS shown, CAST(season_xp AS INTEGER) AS season_xp, season_days AS days, season_hot AS hot_days, round(season_writes / 12.0 / max(season_days, 1), 1) AS hours_a_day, CAST(season_xp / max(season_writes, 1) AS INTEGER) AS xp_per_update, owner_key FROM entries WHERE deleted_at IS NULL AND difficulty = 'normal' AND season_xp > 0 ORDER BY season_xp DESC LIMIT 30"
```

Remove an entry completely (use the `character` value from a query above):

```
npx wrangler d1 execute DB --remote --env production --command "DELETE FROM entries WHERE character = 'CHARACTER_ID'"
```

Block an install, a character, a shown name, or a word inside aliases. Names and words are lower case; a real name is written `name surname@world`:

```
npx wrangler d1 execute DB --remote --env production --command "INSERT OR IGNORE INTO blocked (kind, value) VALUES ('key', 'OWNER_KEY')"
npx wrangler d1 execute DB --remote --env production --command "INSERT OR IGNORE INTO blocked (kind, value) VALUES ('character', 'CHARACTER_ID')"
npx wrangler d1 execute DB --remote --env production --command "INSERT OR IGNORE INTO blocked (kind, value) VALUES ('name', 'rayla petal@balmung')"
npx wrangler d1 execute DB --remote --env production --command "INSERT OR IGNORE INTO blocked (kind, value) VALUES ('word', 'someword')"
```

Blocking does not remove an entry that already exists; delete it as well. A blocked install sees "removed by the maintainer" and stops sending.

Unblock:

```
npx wrangler d1 execute DB --remote --env production --command "DELETE FROM blocked WHERE kind = 'key' AND value = 'OWNER_KEY'"
```

The top list is cached for a minute, so a removal can take that long to show.
