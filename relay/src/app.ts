import { clockIsOff, sha256Hex, verifySigned } from "./auth";
import type { Env } from "./env";
import {
  dayWorth, DIFFICULTY_PACE, hasBlockedWord, isAlias, isCharacterName, isDifficulty, isSearch, isStanding, isWorld, judgeFirst, judgeUpdate, nameKey, prestigeFactor, searchPattern, seasonEnd, seasonGain, seasonOf, tierOf, totalXp,
  type Difficulty, type Limits,
} from "./rules";

export type RefusalCode = "invalid" | "unauthorized" | "taken" | "not_allowed" | "too_fast" | "blocked" | "too_many" | "clock" | "full";

const STATUS: Record<RefusalCode, number> = {
  invalid: 400, unauthorized: 401, taken: 409, not_allowed: 422, too_fast: 422, blocked: 403, too_many: 429, clock: 401, full: 507,
};

class Refusal extends Error {
  constructor(readonly code: RefusalCode, readonly extra: Record<string, unknown> = {}) {
    super(code);
  }
}

const CHARACTER = /^[0-9a-f]{64}$/;
const MAX_BODY_BYTES = 2048;
const MAX_REQUEST_BYTES = 100000;
const TOP = 100;
const TOP_MAX_AGE_SECONDS = 60;
export const TAKEOVER_SECONDS = 30 * 86400;
export const KEPT_AFTER_DELETE_SECONDS = 30 * 86400;

function json(body: unknown, status = 200, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json", ...headers } });
}

/** A number from the config. A mistyped one stops the request, where it would otherwise switch a limit off quietly. */
function setting(name: string, value: string | undefined, least = 0): number {
  const number = Number(value);
  if (value === undefined || value.trim() === "" || !Number.isFinite(number) || number < least) throw new Error(`bad setting ${name}`);
  return number;
}

function limitsOf(env: Env): Limits {
  return {
    rate: setting("RATE_XP_PER_HOUR", env.RATE_XP_PER_HOUR, 1),
    max: setting("ALLOWANCE_MAX_XP", env.ALLOWANCE_MAX_XP),
    firstRate: setting("FIRST_RATE_XP_PER_HOUR", env.FIRST_RATE_XP_PER_HOUR, 1),
    first: setting("FIRST_ALLOWANCE_XP", env.FIRST_ALLOWANCE_XP),
    epoch: setting("EPOCH", String(Math.floor(Date.parse(env.EPOCH) / 1000))),
  };
}

interface EntryRow {
  character: string;
  name: string | null;
  world: string | null;
  alias: string | null;
  prestige: number;
  level: number;
  total_xp: number;
  reached_at: number;
  updated_at: number;
  allowance: number;
  owner_key: string | null;
  deleted_at: number | null;
  season: number;
  season_xp: number;
  season_at: number;
  last_season: number | null;
  last_xp: number | null;
  last_rank: number | null;
  day: number;
  day_xp: number;
  difficulty: Difficulty;
  xp: number;
  season_bucket: number;
  season_days: number;
  season_hot: number;
  season_writes: number;
}

/** A write in the first minutes of a month still counts for the month before: it carries XP earned before midnight. */
export const SEASON_GRACE_SECONDS = 600;
/** One address counts for this many plugin sessions at most. */
export const SESSIONS_PER_ADDRESS = 6;
/** Entries the relay had no record of that one address can add in a UTC day, and listed entries one key can hold. */
export const ENTRIES_MADE_A_DAY = 5;
export const ENTRIES_PER_KEY = 40;

interface SeasonRules {
  thresholds: number[];
  top: number;
}

function seasonRules(env: Env): SeasonRules {
  return { thresholds: env.SEASON_TIERS.split(",").map((t) => setting("SEASON_TIERS", t, 1)), top: setting("SEASON_TOP", env.SEASON_TOP) };
}

/** The tier an entry finished last season in, when it took part in it. */
function lastTier(row: EntryRow, current: number, rules: SeasonRules): number | undefined {
  return row.last_season === current - 1 && row.last_xp !== null
    ? tierOf(row.last_xp, rules.thresholds, row.last_rank, rules.top)
    : undefined;
}

/**
 * Closes every season before `current`: each entry that earned something gets its total and place kept as its last
 * season, and everyone starts the new one at zero. Safe to run any number of times.
 */
export async function closeSeasons(env: Env, current: number): Promise<void> {
  await env.DB.batch([
    env.DB.prepare(
      "UPDATE entries SET last_season = entries.season, last_xp = entries.season_xp, last_rank = r.place, season = ?1, season_xp = 0, season_days = 0, season_hot = 0, season_writes = 0"
      + " FROM (SELECT character AS c, ROW_NUMBER() OVER (PARTITION BY season, difficulty ORDER BY season_xp DESC, season_at ASC, character ASC) AS place"
      + " FROM entries WHERE season < ?1 AND deleted_at IS NULL AND season_xp > 0) AS r WHERE entries.character = r.c",
    ).bind(current),
    env.DB.prepare("UPDATE entries SET season = ?1, season_xp = 0, season_days = 0, season_hot = 0, season_writes = 0 WHERE season < ?1").bind(current),
  ]);
}

export interface HandleOptions {
  /** Serve the top list from the edge cache for a minute. Off in tests that check the list right after a write. */
  cacheTop?: boolean;
  ctx?: ExecutionContext;
}

/** Every request. `now` is in seconds, passed in so tests can move the clock. */
export async function handle(request: Request, env: Env, now: number, options: HandleOptions = {}): Promise<Response> {
  const url = new URL(request.url);
  try {
    if (url.pathname === "/v1/health") return json({ ok: true });

    // Before anything touches the database.
    const address = request.headers.get("cf-connecting-ip") ?? "unknown";
    if (!(await env.LIMITER.limit({ key: address })).success) throw new Refusal("too_many");
    // Nothing the relay takes is bigger than a backup, so a body that says it is isn't read at all.
    if (Number(request.headers.get("content-length") ?? 0) > MAX_REQUEST_BYTES) throw new Refusal("invalid");

    if (request.method === "GET" && (url.pathname === "/v1/board" || url.pathname === "/v1/ranked" || url.pathname === "/v1/search")) {
      const reader = env.LISTS !== "open" ? await member(request, url, env, now) : null;
      if (url.pathname === "/v1/board") return await board(url, env, options, reader);
      if (url.pathname === "/v1/ranked") return await ranked(url, env, now, options, reader);
      return await search(url, env, options);
    }
    if (url.pathname === "/v1/backup") return await backup(request, env, now, address);
    if (url.pathname === "/v1/presence" && (request.method === "PUT" || request.method === "DELETE")) return await presence(request, env, now, options, address);
    if (url.pathname === "/v1/entry" && request.method === "PUT") return await putEntry(request, env, now, address);
    if (url.pathname === "/v1/entry" && request.method === "DELETE") return await deleteEntry(request, env, now);
    return json({ error: "not_found" }, 404);
  } catch (error) {
    if (error instanceof Refusal) {
      // The code and the route only: never a name, a key or a character id. Not the flood limit's own refusals:
      // a flood would write a line for every request of it.
      if (error.code !== "too_many") console.log(`refused ${error.code} ${request.method} ${url.pathname}`);
      return json({ error: error.code, ...error.extra }, STATUS[error.code]);
    }
    // The message too: the database's name columns and indexes, never what was in them.
    console.log(`error ${request.method} ${url.pathname} ${String((error as Error)?.message ?? error).slice(0, 200)}`);
    return json({ error: "server" }, 500);
  }
}

/**
 * The lists are for players who are on them. A read is signed like a write, over an empty body, with the public key
 * in two headers, and the key has to hold a listed entry.
 */
async function member(request: Request, url: URL, env: Env, now: number): Promise<string> {
  if (clockIsOff(request.headers, now)) throw new Refusal("clock", { now });
  const publicKey = { x: request.headers.get("x-board-key-x"), y: request.headers.get("x-board-key-y") };
  const keyId = await verifySigned(request.method, url.pathname, request.headers, "", publicKey, now);
  if (!keyId) throw new Refusal("unauthorized");
  const listed = await env.DB.prepare("SELECT 1 FROM entries WHERE owner_key = ?1 AND deleted_at IS NULL LIMIT 1").bind(keyId).first();
  if (!listed) throw new Refusal("unauthorized");
  return keyId;
}

/**
 * A request's body, read only as far as `most` bytes: past that the rest is dropped unread and the request refused,
 * whatever length it said it had, or if it said none.
 */
async function readText(request: Request, most: number): Promise<string> {
  if (!request.body) return "";
  const reader = request.body.getReader();
  const chunks: Uint8Array[] = [];
  let size = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    size += value.byteLength;
    if (size > most) {
      await reader.cancel();
      throw new Refusal("invalid");
    }
    chunks.push(value);
  }
  const all = new Uint8Array(size);
  let at = 0;
  for (const chunk of chunks) {
    all.set(chunk, at);
    at += chunk.byteLength;
  }
  return new TextDecoder().decode(all);
}

/** The body of a signed write, checked, with the id of the key that signed it. */
async function readSigned(request: Request, now: number): Promise<{ body: Record<string, unknown>; keyId: string }> {
  const text = await readText(request, MAX_BODY_BYTES);
  let body: Record<string, unknown>;
  try {
    const parsed: unknown = JSON.parse(text);
    if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) throw new Error();
    body = parsed as Record<string, unknown>;
  } catch {
    throw new Refusal("invalid");
  }
  const path = new URL(request.url).pathname;
  // Said apart from a bad signature, with the relay's time, so a plugin on a PC with a wrong clock can correct for it.
  if (clockIsOff(request.headers, now)) throw new Refusal("clock", { now });
  const keyId = await verifySigned(request.method, path, request.headers, text, body.publicKey, now);
  if (!keyId) throw new Refusal("unauthorized");
  if (typeof body.character !== "string" || !CHARACTER.test(body.character)) throw new Refusal("invalid");
  return { body, keyId };
}

/** Refuses a blocked key or character, and a blocked name or word when a shown name is given. */
async function checkBlocked(env: Env, keyId: string, character: string, shown: string | null, alias: string | null): Promise<void> {
  const rows = await env.DB.prepare(
    "SELECT kind, value FROM blocked WHERE (kind = 'key' AND value = ?1) OR (kind = 'character' AND value = ?2)"
    + " OR (kind = 'name' AND value = ?3) OR kind = 'word'",
  ).bind(keyId, character, shown ?? "").all<{ kind: string; value: string }>();
  const found = rows.results;
  if (found.some((r) => r.kind === "key" || r.kind === "character")) throw new Refusal("blocked");
  if (shown === null) return;
  if (found.some((r) => r.kind === "name")) throw new Refusal("not_allowed");
  if (alias !== null && hasBlockedWord(alias, found.filter((r) => r.kind === "word").map((r) => r.value)))
    throw new Refusal("not_allowed");
}

async function putEntry(request: Request, env: Env, now: number, address: string): Promise<Response> {
  const { body, keyId } = await readSigned(request, now);
  const character = body.character as string;
  const { prestige, level } = body as { prestige: number; level: number };
  // The XP inside the level and the difficulty the character plays on. Left out, they're none and normal.
  const xp = (body.xp ?? 0) as number;
  const difficulty = body.difficulty ?? "normal";
  if (!isStanding(prestige, level, xp) || !isDifficulty(difficulty)) throw new Refusal("invalid");

  // Either a character name with its world, or an alias, never both.
  const hasAlias = body.alias !== undefined && body.alias !== null;
  const hasName = body.name !== undefined && body.name !== null;
  let name: string | null = null, world: string | null = null, alias: string | null = null;
  if (hasAlias && !hasName && (body.world === undefined || body.world === null) && isAlias(body.alias)) alias = body.alias;
  else if (hasName && !hasAlias && isCharacterName(body.name) && isWorld(body.world)) [name, world] = [body.name, body.world];
  else throw new Refusal("invalid");

  await checkBlocked(env, keyId, character, nameKey(name, world, alias), alias);

  // An alias may look like a full name, so it can't be the name of a character who is on the board under their own.
  if (alias !== null) {
    const sameName = await env.DB.prepare(
      "SELECT 1 FROM entries WHERE deleted_at IS NULL AND name IS NOT NULL AND lower(name) = lower(?1) AND character != ?2 LIMIT 1",
    ).bind(alias, character).first();
    if (sameName) throw new Refusal("taken");
  }

  const total = totalXp(prestige, level, xp);
  const limits = limitsOf(env);
  const current = seasonOf(now - SEASON_GRACE_SECONDS);
  const rules = seasonRules(env);
  const byCharacter = env.DB.prepare("SELECT * FROM entries WHERE character = ?1").bind(character);
  let row = await byCharacter.first<EntryRow>();
  // The first write of a new month closes the old season for everyone, so its final places are kept.
  if (row && row.season < current) {
    await closeSeasons(env, current);
    row = await byCharacter.first<EntryRow>();
  }

  let allowance: number;
  let reachedAt = now;
  let seasonXp = 0;
  let seasonAt = now;
  const day = Math.floor(now / 86400);
  let dayXp = 0;
  let bucket = 0;
  let days = 0, hot = 0, writes = 0;
  // A made-up character costs nothing to send, so an address can only add a few new ones a day and a key can only
  // hold so many. Counted under a hash of the address and the day, which the daily job drops.
  const who = await sha256Hex(`entry:${day}:${address}`);
  if (!row || row.owner_key !== keyId) {
    const [made, held] = await env.DB.batch<Record<string, unknown>>([
      env.DB.prepare("SELECT made FROM backup_use WHERE day = ?1 AND who = ?2").bind(day, who),
      env.DB.prepare("SELECT COUNT(*) AS held FROM entries WHERE owner_key = ?1 AND deleted_at IS NULL").bind(keyId),
    ]);
    if (!row && Number(made?.results[0]?.made ?? 0) >= ENTRIES_MADE_A_DAY) throw new Refusal("too_many");
    if (Number(held?.results[0]?.held ?? 0) >= ENTRIES_PER_KEY) throw new Refusal("too_many");
  }
  if (!row) {
    const verdict = judgeFirst(total, now, limits);
    if (!verdict.ok) throw new Refusal("too_fast", { retryAfter: verdict.retryAfter });
    allowance = verdict.allowance;
  } else {
    // A listed entry belongs to its key, unless it has gone quiet long enough for a new computer to take it over.
    const listed = row.deleted_at === null;
    if (listed && row.owner_key !== keyId && now - row.updated_at < TAKEOVER_SECONDS) throw new Refusal("unauthorized");
    const verdict = judgeUpdate(row.total_xp, row.allowance, row.updated_at, total, now, limits);
    if (!verdict.ok) throw new Refusal("too_fast", { retryAfter: verdict.retryAfter });
    allowance = verdict.allowance;
    if (listed && row.prestige === prestige && row.level === level) reachedAt = row.reached_at;
    // What was earned since the last update counts for the season, without the prestige bonus it was earned with.
    // Nothing earned while off the board counts: joining again starts from the standing joined with.
    // It is given for time played, not for a number claimed: what can be given fills by the clock, holds a few
    // minutes' worth, and a day gives no more than the daily cap.
    dayXp = row.day === day ? row.day_xp : 0;
    // The pace is the fastest real play on normal, and each difficulty's is as much faster or slower as its XP is.
    const pace = DIFFICULTY_PACE[difficulty as Difficulty];
    bucket = Math.min(setting("SEASON_BURST_XP", env.SEASON_BURST_XP) * pace,
      row.season_bucket + (setting("SEASON_RATE_XP_PER_HOUR", env.SEASON_RATE_XP_PER_HOUR) * pace * Math.max(0, now - row.updated_at)) / 3600);
    const room = Math.max(0, setting("SEASON_DAILY_XP", env.SEASON_DAILY_XP) - dayXp);
    const counted = listed ? Math.min(room, bucket, seasonGain(total - row.total_xp, row.prestige, row.level)) : 0;
    bucket -= counted;
    // The more of it there is in a day, the less each part is worth.
    const steps = env.SEASON_DAILY_STEPS.split(",").map((s) => setting("SEASON_DAILY_STEPS", s, 1));
    const earned = dayWorth(dayXp + counted, steps) - dayWorth(dayXp, steps);
    const last = steps[steps.length - 1]!;
    // Each difficulty has its own season board, so a total earned on one doesn't come along to another.
    const moved = row.difficulty !== difficulty;
    seasonXp = moved ? 0 : row.season_xp + earned;
    seasonAt = moved || earned > 0 ? now : row.season_at;
    // For the maintainer: how this season's total came about.
    days = moved ? 0 : row.season_days + (counted > 0 && dayXp === 0 ? 1 : 0);
    hot = moved ? 0 : row.season_hot + (dayXp < last && dayXp + counted >= last ? 1 : 0);
    writes = moved ? 0 : row.season_writes + (counted > 0 ? 1 : 0);
    dayXp += counted;
  }

  // A character's own name wins over an alias that copies it: that alias entry comes off the board, and its owner
  // is told the alias is taken the next time their plugin sends.
  // Both in one transaction: when the name itself turns out to be taken, the alias stays where it was.
  const evict = name === null ? [] : [
    env.DB.prepare(
      "UPDATE entries SET name = NULL, world = NULL, alias = NULL, owner_key = NULL, deleted_at = ?3"
      + " WHERE deleted_at IS NULL AND alias IS NOT NULL AND lower(alias) = lower(?1) AND character != ?2",
    ).bind(name, character, now),
  ];

  const count = row ? [] : [
    env.DB.prepare("INSERT INTO backup_use (day, who, made, writes) VALUES (?1, ?2, 1, 0) ON CONFLICT (day, who) DO UPDATE SET made = made + 1").bind(day, who),
  ];

  try {
    await env.DB.batch([...evict, ...count, env.DB.prepare(
      "INSERT INTO entries (character, name, world, alias, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key, deleted_at,"
      + " season, season_xp, season_at, day, day_xp, difficulty, xp, season_bucket, season_days, season_hot, season_writes)"
      + " VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, NULL, ?12, ?13, ?14, ?15, ?16, ?17, ?18, ?19, ?20, ?21, ?22)"
      + " ON CONFLICT (character) DO UPDATE SET name = excluded.name, world = excluded.world, alias = excluded.alias,"
      + " prestige = excluded.prestige, level = excluded.level, total_xp = excluded.total_xp, reached_at = excluded.reached_at,"
      + " updated_at = excluded.updated_at, allowance = excluded.allowance, owner_key = excluded.owner_key, deleted_at = NULL,"
      + " season = excluded.season, season_xp = excluded.season_xp, season_at = excluded.season_at, day = excluded.day, day_xp = excluded.day_xp,"
      + " difficulty = excluded.difficulty, xp = excluded.xp, season_bucket = excluded.season_bucket, season_days = excluded.season_days,"
      + " season_hot = excluded.season_hot, season_writes = excluded.season_writes",
    ).bind(character, name, world, alias, prestige, level, total, reachedAt, now, allowance, keyId, current, seasonXp, seasonAt, day, dayXp, difficulty, xp, bucket, days, hot, writes)]);
  } catch (error) {
    if (String((error as Error)?.message ?? error).includes("UNIQUE")) throw new Refusal("taken");
    throw error;
  }
  // The tier reached so far by total alone, and last season's final tier: what the plugin rewards.
  const last = row ? lastTier(row, current, rules) : undefined;
  return json({
    ok: true, prestige, level, seasonXp: Math.floor(seasonXp), tier: tierOf(seasonXp, rules.thresholds),
    ...(last === undefined ? {} : { lastTier: last }),
  });
}

async function deleteEntry(request: Request, env: Env, now: number): Promise<Response> {
  const { body, keyId } = await readSigned(request, now);
  const character = body.character as string;
  await checkBlocked(env, keyId, character, null, null);

  const row = await env.DB.prepare("SELECT owner_key, deleted_at FROM entries WHERE character = ?1")
    .bind(character).first<Pick<EntryRow, "owner_key" | "deleted_at">>();
  if (!row || row.deleted_at !== null) return json({ ok: true });
  if (row.owner_key !== keyId) throw new Refusal("unauthorized");

  // The name goes at once. The standing and allowance stay, nameless, so joining again doesn't reset the speed limit.
  await env.DB.prepare(
    "UPDATE entries SET name = NULL, world = NULL, alias = NULL, owner_key = NULL, deleted_at = ?2 WHERE character = ?1",
  ).bind(character, now).run();
  return json({ ok: true });
}

interface Listed {
  rank: number;
  name: string;
  world?: string;
  /** True when the name is an alias the player picked, so the page can say so. */
  alias?: boolean;
  prestige: number;
  level: number;
}

const ORDER = "prestige DESC, level DESC, reached_at ASC, character ASC";

async function topList(env: Env, difficulty: Difficulty): Promise<{ entries: Listed[]; total: number }> {
  const [top, count] = await env.DB.batch<Record<string, unknown>>([
    env.DB.prepare(`SELECT name, world, alias, prestige, level FROM entries WHERE deleted_at IS NULL AND difficulty = ?1 ORDER BY ${ORDER} LIMIT ${TOP}`).bind(difficulty),
    env.DB.prepare("SELECT COUNT(*) AS total FROM entries WHERE deleted_at IS NULL AND difficulty = ?1").bind(difficulty),
  ]);
  const entries = (top?.results ?? []).map((r, i) => shown(r as unknown as EntryRow, i + 1));
  return { entries, total: Number(count?.results[0]?.total ?? 0) };
}

/**
 * The character a list is asked for, and the difficulty to show: the one asked for, else theirs, else normal.
 * `reader` is the key that signed the request: an entry is only answered about to its own key, so a character id
 * can't be used to find out the alias someone else is listed under.
 */
async function listFor(url: URL, env: Env, reader: string | null): Promise<{ row: EntryRow | null; difficulty: Difficulty }> {
  const character = url.searchParams.get("character");
  const found = character && CHARACTER.test(character)
    ? await env.DB.prepare("SELECT * FROM entries WHERE character = ?1 AND deleted_at IS NULL").bind(character).first<EntryRow>()
    : null;
  const row = found && (reader === null || found.owner_key === reader) ? found : null;
  const asked = url.searchParams.get("difficulty");
  return { row, difficulty: isDifficulty(asked) ? asked : row?.difficulty ?? "normal" };
}

function shown(row: Pick<EntryRow, "name" | "world" | "alias" | "prestige" | "level">, rank: number): Listed {
  return row.alias !== null
    ? { rank, name: row.alias, alias: true, prestige: row.prestige, level: row.level }
    : { rank, name: row.name ?? "", world: row.world ?? "", prestige: row.prestige, level: row.level };
}

async function board(url: URL, env: Env, options: HandleOptions, reader: string | null): Promise<Response> {
  const { row, difficulty } = await listFor(url, env, reader);
  let list: { entries: Listed[]; total: number } | null = null;
  const cacheKey = new Request(`https://corruption-board.cache/v1/top/${difficulty}`);
  if (options.cacheTop) {
    const hit = await caches.default.match(cacheKey);
    if (hit) list = await hit.json();
  }
  if (!list) {
    list = await topList(env, difficulty);
    if (options.cacheTop) {
      const store = caches.default.put(cacheKey, json(list, 200, { "cache-control": `max-age=${TOP_MAX_AGE_SECONDS}` }));
      if (options.ctx) options.ctx.waitUntil(store);
      else await store;
    }
  }

  // The own rank is among those on the same difficulty, so it's only given with that board.
  let you: Listed | undefined;
  if (row && row.difficulty === difficulty) {
    const ahead = await env.DB.prepare(
      "SELECT COUNT(*) AS ahead FROM entries WHERE deleted_at IS NULL AND difficulty = ?5 AND (prestige > ?1 OR (prestige = ?1 AND (level > ?2"
      + " OR (level = ?2 AND (reached_at < ?3 OR (reached_at = ?3 AND character < ?4))))))",
    ).bind(row.prestige, row.level, row.reached_at, row.character, difficulty).first<{ ahead: number }>();
    you = shown(row, Number(ahead?.ahead ?? 0) + 1);
  }
  return json({ difficulty, ...(row ? { yours: row.difficulty } : {}), ...list, ...(you ? { you } : {}) });
}

const SEASON_ORDER = "season_xp DESC, season_at ASC, character ASC";

interface Ranked {
  rank: number;
  name: string;
  world?: string;
  alias?: boolean;
  xp: number;
  tier: number;
}

function rankedRow(row: Pick<EntryRow, "name" | "world" | "alias" | "season_xp">, rank: number, rules: SeasonRules): Ranked {
  const who = row.alias !== null ? { name: row.alias, alias: true } : { name: row.name ?? "", world: row.world ?? "" };
  return { rank, ...who, xp: Math.floor(row.season_xp), tier: tierOf(row.season_xp, rules.thresholds, rank, rules.top) };
}

/** This season's board on one difficulty: everyone who has earned something in it, ranked by that alone. */
async function ranked(url: URL, env: Env, now: number, options: HandleOptions, reader: string | null): Promise<Response> {
  const current = seasonOf(now);
  const rules = seasonRules(env);
  const { row, difficulty } = await listFor(url, env, reader);
  let list: { entries: Ranked[]; total: number } | null = null;
  const cacheKey = new Request(`https://corruption-board.cache/v1/ranked/${current}/${difficulty}`);
  if (options.cacheTop) {
    const hit = await caches.default.match(cacheKey);
    if (hit) list = await hit.json();
  }
  if (!list) {
    const [top, count] = await env.DB.batch<Record<string, unknown>>([
      env.DB.prepare(
        `SELECT name, world, alias, season_xp FROM entries WHERE deleted_at IS NULL AND difficulty = ?2 AND season = ?1 AND season_xp > 0 ORDER BY ${SEASON_ORDER} LIMIT ${TOP}`,
      ).bind(current, difficulty),
      env.DB.prepare("SELECT COUNT(*) AS total FROM entries WHERE deleted_at IS NULL AND difficulty = ?2 AND season = ?1 AND season_xp > 0").bind(current, difficulty),
    ]);
    list = {
      entries: (top?.results ?? []).map((r, i) => rankedRow(r as unknown as EntryRow, i + 1, rules)),
      total: Number(count?.results[0]?.total ?? 0),
    };
    if (options.cacheTop) {
      const store = caches.default.put(cacheKey, json(list, 200, { "cache-control": `max-age=${TOP_MAX_AGE_SECONDS}` }));
      if (options.ctx) options.ctx.waitUntil(store);
      else await store;
    }
  }

  const answer: Record<string, unknown> = {
    season: current, endsAt: seasonEnd(current), tiers: rules.thresholds, top: rules.top, difficulty, ...(row ? { yours: row.difficulty } : {}), ...list,
  };
  if (row && row.difficulty === difficulty) {
    // An entry still on an older season has earned nothing in this one yet.
    const xp = row.season === current ? row.season_xp : 0;
    let place: number | null = null;
    if (xp > 0) {
      const ahead = await env.DB.prepare(
        "SELECT COUNT(*) AS ahead FROM entries WHERE deleted_at IS NULL AND difficulty = ?5 AND season = ?1 AND (season_xp > ?2"
        + " OR (season_xp = ?2 AND (season_at < ?3 OR (season_at = ?3 AND character < ?4))))",
      ).bind(current, row.season_xp, row.season_at, row.character, difficulty).first<{ ahead: number }>();
      place = Number(ahead?.ahead ?? 0) + 1;
    }
    answer.you = { ...rankedRow({ ...row, season_xp: xp }, place ?? 0, rules), rank: place };
    const last = lastTier(row, current, rules);
    if (last !== undefined) answer.last = { tier: last, rank: row.last_rank };
  }
  return json(answer);
}

const SEARCH_MAX = 20;

/** Entries on one difficulty's board whose shown name contains the text, each with its rank there. */
async function search(url: URL, env: Env, options: HandleOptions): Promise<Response> {
  const text = url.searchParams.get("q");
  if (!isSearch(text)) throw new Refusal("invalid");
  const asked = url.searchParams.get("difficulty");
  const difficulty: Difficulty = isDifficulty(asked) ? asked : "normal";
  // The same search within a minute is answered from the cache: it reads the whole board otherwise.
  const cacheKey = new Request(`https://corruption-board.cache/v1/search/${difficulty}/${encodeURIComponent(text.trim().toLowerCase())}`);
  if (options.cacheTop) {
    const hit = await caches.default.match(cacheKey);
    if (hit) return json(await hit.json());
  }
  const rows = await env.DB.prepare(
    "SELECT name, world, alias, prestige, level, rank FROM ("
    + `SELECT name, world, alias, prestige, level, ROW_NUMBER() OVER (ORDER BY ${ORDER}) AS rank FROM entries WHERE deleted_at IS NULL AND difficulty = ?2`
    + `) WHERE lower(coalesce(alias, name)) LIKE ?1 ESCAPE '\\' ORDER BY rank LIMIT ${SEARCH_MAX}`,
  ).bind(searchPattern(text), difficulty).all<EntryRow & { rank: number }>();
  const answer = { difficulty, entries: rows.results.map((r) => shown(r, Number(r.rank))) };
  if (options.cacheTop) {
    const store = caches.default.put(cacheKey, json(answer, 200, { "cache-control": `max-age=${TOP_MAX_AGE_SECONDS}` }));
    if (options.ctx) options.ctx.waitUntil(store);
    else await store;
  }
  return json(answer);
}

/** A plugin session counts as online for this long after it last said it was here. */
export const ONLINE_SECONDS = 15 * 60;

/** Notes that a plugin session is here and answers how many are. The id is random per session and says nothing else. */
async function presence(request: Request, env: Env, now: number, options: HandleOptions, address: string): Promise<Response> {
  const text = await readText(request, 200);
  let id: unknown;
  try { id = (JSON.parse(text) as { id?: unknown }).id; } catch { throw new Refusal("invalid"); }
  if (typeof id !== "string" || !/^[0-9a-f]{32}$/.test(id)) throw new Refusal("invalid");
  // The plugin unloaded: the session stops counting now, not a quarter of an hour from now.
  if (request.method === "DELETE") {
    await env.DB.prepare("DELETE FROM presence WHERE id = ?1").bind(id).run();
    return json({ ok: true });
  }
  // A session that is already counted stays; a new one is only added while its address has room for it, so the
  // number can't be pushed up from one place. The address is kept as a hash with the day, and goes with the row.
  const who = await sha256Hex(`presence:${Math.floor(now / 86400)}:${address}`);
  await env.DB.prepare(
    "INSERT INTO presence (id, seen, who) SELECT ?1, ?2, ?3 WHERE EXISTS (SELECT 1 FROM presence WHERE id = ?1)"
    + ` OR (SELECT COUNT(*) FROM presence WHERE who = ?3 AND seen > ?4) < ${SESSIONS_PER_ADDRESS}`
    + " ON CONFLICT (id) DO UPDATE SET seen = excluded.seen",
  ).bind(id, now, who, now - ONLINE_SECONDS).run();

  // Counting reads a row for everyone online, so the number is worked out once a minute and shared, not on every ping.
  const cacheKey = new Request("https://corruption-board.cache/v1/online");
  if (options.cacheTop) {
    const hit = await caches.default.match(cacheKey);
    if (hit) return json(await hit.json());
  }
  const row = await env.DB.prepare("SELECT COUNT(*) AS n FROM presence WHERE seen > ?1").bind(now - ONLINE_SECONDS).first<{ n: number }>();
  const answer = { online: Math.max(1, Number(row?.n ?? 0)) };
  if (options.cacheTop) {
    const store = caches.default.put(cacheKey, json(answer, 200, { "cache-control": `max-age=${TOP_MAX_AGE_SECONDS}` }));
    if (options.ctx) options.ctx.waitUntil(store);
    else await store;
  }
  return json(answer);
}

const BACKUP_ID = /^[0-9a-f]{64}$/;
const BACKUP_DATA = /^[A-Za-z0-9_-]+$/;
/** About 64 KB of encrypted data. A real one is a tenth of that. */
export const BACKUP_MAX_CHARS = 90000;
/** One address, one UTC day. */
export const BACKUP_MADE_A_DAY = 5;
export const BACKUP_WRITES_A_DAY = 40;
export const BACKUP_KEPT_SECONDS = 365 * 86400;

/**
 * A player's backup: stored, fetched or deleted by an id that is a hash of their backup code, sent in a header so it
 * never shows in a logged path. The data is encrypted with that code on their PC; the relay only keeps it.
 */
async function backup(request: Request, env: Env, now: number, address: string): Promise<Response> {
  const id = request.headers.get("x-backup-id") ?? "";
  if (!BACKUP_ID.test(id)) throw new Refusal("invalid");

  if (request.method === "GET") {
    const row = await env.DB.prepare("SELECT data, updated_at FROM backups WHERE id = ?1").bind(id).first<{ data: string; updated_at: number }>();
    return row ? json({ data: row.data, updatedAt: row.updated_at }) : json({ error: "not_found" }, 404);
  }
  if (request.method === "DELETE") {
    await env.DB.prepare("DELETE FROM backups WHERE id = ?1").bind(id).run();
    return json({ ok: true });
  }
  if (request.method !== "PUT") return json({ error: "not_found" }, 404);

  const data = await readText(request, BACKUP_MAX_CHARS);
  if (data.length < 40 || data.length > BACKUP_MAX_CHARS || !BACKUP_DATA.test(data)) throw new Refusal("invalid");
  const day = Math.floor(now / 86400);
  const who = await sha256Hex(`backup:${day}:${address}`);
  const [used, existing] = await env.DB.batch<Record<string, unknown>>([
    env.DB.prepare("SELECT made, writes FROM backup_use WHERE day = ?1 AND who = ?2").bind(day, who),
    env.DB.prepare("SELECT 1 AS found FROM backups WHERE id = ?1").bind(id),
  ]);
  const isNew = (existing?.results.length ?? 0) === 0;
  const made = Number(used?.results[0]?.made ?? 0);
  const writes = Number(used?.results[0]?.writes ?? 0);
  if (writes >= BACKUP_WRITES_A_DAY || (isNew && made >= BACKUP_MADE_A_DAY)) throw new Refusal("too_many");
  // Counted only for a new one: an update to a backup that's already there doesn't add to them.
  if (isNew) {
    const count = await env.DB.prepare("SELECT COUNT(*) AS total FROM backups").first<{ total: number }>();
    if (Number(count?.total ?? 0) >= setting("BACKUP_MAX_COUNT", env.BACKUP_MAX_COUNT)) throw new Refusal("full");
  }

  await env.DB.batch([
    env.DB.prepare("INSERT INTO backups (id, data, updated_at) VALUES (?1, ?2, ?3) ON CONFLICT (id) DO UPDATE SET data = ?2, updated_at = ?3")
      .bind(id, data, now),
    env.DB.prepare("INSERT INTO backup_use (day, who, made, writes) VALUES (?1, ?2, ?3, 1)"
      + " ON CONFLICT (day, who) DO UPDATE SET made = made + ?3, writes = writes + 1").bind(day, who, isNew ? 1 : 0),
  ]);
  return json({ ok: true, updatedAt: now });
}

/** Drops the nameless records of entries deleted long enough ago. */
export async function purgeDeleted(env: Env, now: number): Promise<void> {
  await env.DB.prepare("DELETE FROM entries WHERE deleted_at IS NOT NULL AND deleted_at < ?1")
    .bind(now - KEPT_AFTER_DELETE_SECONDS).run();
  await env.DB.prepare("DELETE FROM presence WHERE seen < ?1").bind(now - 86400).run();
  // A backup nobody has refreshed for a year, and yesterday's counts of who wrote how many.
  await env.DB.prepare("DELETE FROM backups WHERE updated_at < ?1").bind(now - BACKUP_KEPT_SECONDS).run();
  await env.DB.prepare("DELETE FROM backup_use WHERE day < ?1").bind(Math.floor(now / 86400)).run();
}
