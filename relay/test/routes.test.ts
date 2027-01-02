import { env } from "cloudflare:test";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { Env } from "../src/env";
import { handle, purgeDeleted } from "../src/app";
import worker from "../src/index";
import { closeSeasons } from "../src/app";
import { seasonOf, xpTo } from "../src/rules";
import { block, board, characterId, DAY, del, find, here, HOUR, read, newInstall, put, putWith, ranked, rowOf, signed, T0, unpaced } from "./helpers";

const real = { name: "Rayla Petal", world: "Balmung" };

describe("health", () => {
  it("answers", async () => {
    const response = await handle(new Request("https://board.test/v1/health"), env, T0);
    expect(await response.json()).toEqual({ ok: true });
  });
});

describe("PUT /v1/entry", () => {
  it("creates one entry and updates the same one", async () => {
    const me = await newInstall();
    const id = characterId(1);
    expect((await put(me, { character: id, ...real, prestige: 0, level: 12 }, T0)).body).toEqual({ ok: true, prestige: 0, level: 12, seasonXp: 0, tier: 0 });
    expect((await put(me, { character: id, ...real, prestige: 0, level: 13 }, T0 + HOUR)).status).toBe(200);
    const list = (await board(T0 + HOUR)).body;
    expect(list.total).toBe(1);
    expect(list.entries).toEqual([{ rank: 1, name: "Rayla Petal", world: "Balmung", prestige: 0, level: 13 }]);
  });

  it("refuses a bad signature, an old timestamp and a missing key", async () => {
    const me = await newInstall();
    const fields = { character: characterId(1), ...real, prestige: 0, level: 2 };
    expect((await put(me, fields, T0, { tamper: JSON.stringify({ ...fields, level: 99, publicKey: me.publicKey }) })).body.error).toBe("unauthorized");
    // A wrong clock is said apart, with the relay's time to correct by.
    expect((await put(me, fields, T0, { timestamp: T0 - HOUR })).body).toEqual({ error: "clock", now: T0 });
    const bare = new Request("https://board.test/v1/entry", { method: "PUT", body: JSON.stringify(fields) });
    expect((await handle(bare, env, T0)).status).toBe(401);
    expect(await rowOf(characterId(1))).toBeNull();
  });

  it("refuses another key, until the entry has been quiet for 30 days", async () => {
    const first = await newInstall();
    const second = await newInstall();
    const id = characterId(1);
    await put(first, { character: id, ...real, prestige: 0, level: 5 }, T0);
    expect((await put(second, { character: id, ...real, prestige: 0, level: 6 }, T0 + 7 * DAY)).body.error).toBe("unauthorized");
    expect((await put(second, { character: id, ...real, prestige: 0, level: 6 }, T0 + 31 * DAY)).status).toBe(200);
    // The new key owns it now.
    expect((await put(first, { character: id, ...real, prestige: 0, level: 6 }, T0 + 32 * DAY)).body.error).toBe("unauthorized");
    expect((await rowOf(id))!.owner_key).toBe(second.keyId);
  });

  it("bounds the standing and the shape of the request", async () => {
    const me = await newInstall();
    const id = characterId(1);
    for (const bad of [
      { character: id, ...real, prestige: 0, level: 100001 },
      { character: id, ...real, prestige: 0, level: 5, xp: 999999 },
      { character: id, ...real, prestige: 0, level: 5, difficulty: "easy" },
      { character: id, ...real, prestige: -1, level: 5 },
      { character: id, ...real, prestige: 1000, level: 5 },
      { character: "nope", ...real, prestige: 0, level: 5 },
      { character: id, name: "Rayla Petal", prestige: 0, level: 5 },
      { character: id, ...real, alias: "Both", prestige: 0, level: 5 },
      { character: id, alias: "Two  Spaces", prestige: 0, level: 5 },
      { character: id, prestige: 0, level: 5 },
    ]) expect((await put(me, bad, T0)).body.error).toBe("invalid");
  });

  it("keeps names and aliases to one entry each, whatever the case", async () => {
    const a = await newInstall();
    const b = await newInstall();
    await put(a, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    await put(a, { character: characterId(2), alias: "Nightbloom", prestige: 0, level: 5 }, T0);
    expect((await put(b, { character: characterId(3), name: "rayla petal", world: "balmung", prestige: 0, level: 5 }, T0)).body.error).toBe("taken");
    expect((await put(b, { character: characterId(3), alias: "nightbloom", prestige: 0, level: 5 }, T0)).body.error).toBe("taken");
    // The same name on another world is someone else.
    expect((await put(b, { character: characterId(3), name: "Rayla Petal", world: "Mateus", prestige: 0, level: 5 }, T0)).status).toBe(200);
  });

  it("takes an alias of several words, marks it as one, and keeps it off a name someone is listed under", async () => {
    const a = await newInstall();
    const b = await newInstall();
    await put(a, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await put(b, { character: characterId(2), alias: "rayla petal", prestige: 0, level: 9 }, T0)).body.error).toBe("taken");
    expect((await put(b, { character: characterId(2), alias: "Rayla Velvet", prestige: 0, level: 9 }, T0)).status).toBe(200);
    // A character may use their own name as an alias, to appear without a world.
    expect((await put(a, { character: characterId(1), alias: "Rayla Petal", prestige: 0, level: 5 }, T0 + 60)).status).toBe(200);
    expect((await board(T0 + 60)).body.entries).toEqual([
      { rank: 1, name: "Rayla Velvet", alias: true, prestige: 0, level: 9 },
      { rank: 2, name: "Rayla Petal", alias: true, prestige: 0, level: 5 },
    ]);
  });

  it("lets an owner change its shown name, which frees the old one and keeps its place", async () => {
    const a = await newInstall();
    const b = await newInstall();
    await put(a, { character: characterId(1), alias: "Nightbloom", prestige: 1, level: 40 }, T0);
    await put(b, { character: characterId(2), alias: "Latecomer", prestige: 1, level: 40 }, T0 + HOUR);
    expect((await put(a, { character: characterId(1), alias: "Dawnbloom", prestige: 1, level: 40 }, T0 + 2 * HOUR)).status).toBe(200);
    const list = (await board(T0 + 2 * HOUR)).body;
    expect(list.entries.map((e: any) => e.name)).toEqual(["Dawnbloom", "Latecomer"]);
    expect(list.entries[0].world).toBeUndefined();
    expect((await put(b, { character: characterId(2), alias: "Nightbloom", prestige: 1, level: 40 }, T0 + 3 * HOUR)).status).toBe(200);
  });

  it("stores no name or world for an alias entry", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    await put(me, { character: characterId(1), alias: "Nightbloom", prestige: 0, level: 5 }, T0 + 60);
    const row = (await rowOf(characterId(1)))!;
    expect([row.name, row.world, row.alias]).toEqual([null, null, "Nightbloom"]);
    expect(Object.keys(row).sort()).toEqual([
      "alias", "allowance", "character", "day", "day_xp", "deleted_at", "difficulty", "last_rank", "last_season", "last_xp", "level", "name", "owner_key", "prestige",
      "reached_at", "season", "season_at", "season_bucket", "season_days", "season_hot", "season_writes", "season_xp", "total_xp", "updated_at", "world", "xp",
    ]);
  });

  it("refuses progress that is too fast and leaves the entry as it was", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, ...real, prestige: 0, level: 12 }, T0);
    const before = await rowOf(id);
    const refused = await put(me, { character: id, ...real, prestige: 5, level: 1 }, T0 + 60);
    expect(refused.body.error).toBe("too_fast");
    expect(refused.body.retryAfter).toBeGreaterThan(0);
    expect(await rowOf(id)).toEqual(before);
    // A gain that fits is accepted later.
    expect((await put(me, { character: id, ...real, prestige: 0, level: 50 }, T0 + 60)).body.error).toBe("too_fast");
    expect((await put(me, { character: id, ...real, prestige: 0, level: 50 }, T0 + 4 * HOUR)).status).toBe(200);
  });

  it("caps a first standing and makes no entry above the cap", async () => {
    const me = await newInstall();
    expect((await put(me, { character: characterId(1), ...real, prestige: 500, level: 1 }, T0)).body.error).toBe("too_fast");
    expect(await rowOf(characterId(1))).toBeNull();
    expect((await put(me, { character: characterId(1), ...real, prestige: 2, level: 40 }, T0)).status).toBe(200);
    // A new entry starts with a few hours of allowance.
    expect((await rowOf(characterId(1)))!.allowance).toBe(36000);
  });

  it("accepts a lower standing", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 1, level: 50 }, T0);
    expect((await put(me, { character: characterId(1), ...real, prestige: 0, level: 1 }, T0 + 60)).status).toBe(200);
    expect((await board(T0 + 60)).body.entries[0]).toMatchObject({ prestige: 0, level: 1 });
  });

  it("refuses a blocked key, a blocked character, a blocked name and a blocked word", async () => {
    const me = await newInstall();
    const other = await newInstall();
    await block("key", me.keyId);
    expect((await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0)).body.error).toBe("blocked");
    expect(await rowOf(characterId(1))).toBeNull();
    await block("character", characterId(2));
    expect((await put(other, { character: characterId(2), ...real, prestige: 0, level: 5 }, T0)).body.error).toBe("blocked");
    await block("name", "rayla petal@balmung");
    expect((await put(other, { character: characterId(3), ...real, prestige: 0, level: 5 }, T0)).body.error).toBe("not_allowed");
    await block("name", "nightbloom");
    expect((await put(other, { character: characterId(3), alias: "NightBloom", prestige: 0, level: 5 }, T0)).body.error).toBe("not_allowed");
    await block("word", "slur");
    expect((await put(other, { character: characterId(3), alias: "xXSlurXx", prestige: 0, level: 5 }, T0)).body.error).toBe("not_allowed");
    expect((await put(other, { character: characterId(3), alias: "Dawnbloom", prestige: 0, level: 5 }, T0)).status).toBe(200);
  });
});

describe("DELETE /v1/entry", () => {
  it("removes the entry from the list and frees its name", async () => {
    const me = await newInstall();
    const other = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await del(me, characterId(1), T0 + 60)).body).toEqual({ ok: true });
    expect((await board(T0 + 60)).body).toEqual({ difficulty: "normal", entries: [], total: 0 });
    const row = (await rowOf(characterId(1)))!;
    expect([row.name, row.world, row.alias, row.owner_key]).toEqual([null, null, null, null]);
    expect((await put(other, { character: characterId(2), ...real, prestige: 0, level: 5 }, T0 + 60)).status).toBe(200);
  });

  it("succeeds when nothing is there, and twice in a row", async () => {
    const me = await newInstall();
    expect((await del(me, characterId(9), T0)).body).toEqual({ ok: true });
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    await del(me, characterId(1), T0);
    expect((await del(me, characterId(1), T0)).body).toEqual({ ok: true });
  });

  it("refuses another key", async () => {
    const me = await newInstall();
    const other = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await del(other, characterId(1), T0)).body.error).toBe("unauthorized");
    expect((await board(T0)).body.total).toBe(1);
  });

  it("keeps the speed limit across leaving and joining again", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, ...real, prestige: 0, level: 12 }, T0);
    await del(me, id, T0 + 60);
    expect((await put(me, { character: id, ...real, prestige: 3, level: 1 }, T0 + DAY)).body.error).toBe("too_fast");
    // Any key may bring it back: the record has no owner.
    const newPc = await newInstall();
    expect((await put(newPc, { character: id, ...real, prestige: 0, level: 14 }, T0 + DAY)).status).toBe(200);
    expect((await board(T0 + DAY)).body.total).toBe(1);
  });

  it("drops the nameless record after 30 days", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 12 }, T0);
    await put(me, { character: characterId(2), alias: "Staying", prestige: 0, level: 12 }, T0);
    await del(me, characterId(1), T0);
    await purgeDeleted(env, T0 + 29 * DAY);
    expect(await rowOf(characterId(1))).not.toBeNull();
    await worker.scheduled({} as ScheduledController, env, { waitUntil: () => {} } as unknown as ExecutionContext);
    await purgeDeleted(env, T0 + 31 * DAY);
    expect(await rowOf(characterId(1))).toBeNull();
    expect(await rowOf(characterId(2))).not.toBeNull();
  });
});

describe("GET /v1/board", () => {
  it("ranks by prestige, then level, then who got there first", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), alias: "HighLevel", prestige: 1, level: 99 }, T0);
    await put(me, { character: characterId(2), alias: "HighPrestige", prestige: 2, level: 5 }, T0);
    await put(me, { character: characterId(3), alias: "SecondThere", prestige: 1, level: 40 }, T0 + 60);
    await put(me, { character: characterId(4), alias: "FirstThere", prestige: 1, level: 40 }, T0);
    const list = (await board(T0 + 60)).body;
    expect(list.entries.map((e: any) => [e.rank, e.name])).toEqual([[1, "HighPrestige"], [2, "HighLevel"], [3, "FirstThere"], [4, "SecondThere"]]);
  });

  it("serves the first 100 with the count, and an own rank outside them", async () => {
    const rows = [];
    for (let i = 1; i <= 250; i++)
      rows.push(env.DB.prepare(
        "INSERT INTO entries (character, alias, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key) VALUES (?1, ?2, 0, 5, 0, ?3, ?3, 0, 'k')",
      ).bind(characterId(i), `Player${i}`, T0 + i));
    await env.DB.batch(rows);
    const list = (await board(T0, characterId(240))).body;
    expect(list.total).toBe(250);
    expect(list.entries).toHaveLength(100);
    expect(list.entries[99]).toEqual({ rank: 100, name: "Player100", alias: true, prestige: 0, level: 5 });
    expect(list.you).toEqual({ rank: 240, name: "Player240", alias: true, prestige: 0, level: 5 });
  });

  it("gives no own rank for an unknown or malformed character", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await board(T0, characterId(7))).body.you).toBeUndefined();
    expect((await board(T0, "not-an-id")).body.you).toBeUndefined();
  });

  it("never shows identifiers or the allowance", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    const text = JSON.stringify((await board(T0, characterId(1))).body);
    for (const secret of ["character", "owner_key", "allowance", characterId(1), me.keyId]) expect(text).not.toContain(secret);
  });

  it("serves the top list from the cache for a minute when asked to", async () => {
    const me = await newInstall();
    const get = async () => (await (await handle(new Request("https://board.test/v1/board"), { ...env, LISTS: "open" }, T0, { cacheTop: true })).json()) as any;
    expect((await get()).total).toBe(0);
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await get()).total).toBe(0);
    expect((await board(T0)).body.total).toBe(1);
  });
});

describe("ranked seasons", () => {
  const season = seasonOf(T0);
  const seed = (n: number, xp: number, at = T0, alias = `Player${n}`) => env.DB.prepare(
    "INSERT INTO entries (character, alias, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key, season, season_xp, season_at)"
    + " VALUES (?1, ?2, 0, 5, 0, ?3, ?3, 0, 'k', ?4, ?5, ?3)",
  ).bind(characterId(n), alias, at, season, xp);

  it("starts a new entry at nothing and counts what it earns after joining", async () => {
    const me = await newInstall();
    const id = characterId(1);
    const joined = await put(me, { character: id, alias: "Newcomer", prestige: 0, level: 12 }, T0);
    expect(joined.body).toMatchObject({ seasonXp: 0, tier: 0 });
    expect((await ranked(T0, id)).body).toMatchObject({ season, entries: [], total: 0, you: { rank: null, xp: 0, tier: 0 } });

    // Level 12 is in the second corruption tier, which pays 5% more: that's taken out.
    const earned = Math.floor((xpTo(14) - xpTo(12)) / 1.05);
    expect((await put(me, { character: id, alias: "Newcomer", prestige: 0, level: 14 }, T0 + HOUR)).body).toMatchObject({ seasonXp: earned, tier: 0 });
    const list = (await ranked(T0 + HOUR, id)).body;
    expect(list.entries).toEqual([{ rank: 1, name: "Newcomer", alias: true, xp: earned, tier: 0 }]);
    expect(list.you).toEqual({ rank: 1, name: "Newcomer", alias: true, xp: earned, tier: 0 });
    expect(list.tiers).toEqual([10000, 40000, 120000, 300000]);
    expect(list.endsAt).toBe(Math.floor(Date.parse("2027-12-01T00:00:00Z") / 1000));
  });

  it("counts the same levels the same for a veteran, without the prestige bonus", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), alias: "Newcomer", prestige: 0, level: 12 }, T0);
    await put(me, { character: characterId(2), alias: "Veteran", prestige: 4, level: 12 }, T0);
    await put(me, { character: characterId(1), alias: "Newcomer", prestige: 0, level: 14 }, T0 + HOUR);
    await put(me, { character: characterId(2), alias: "Veteran", prestige: 4, level: 14 }, T0 + HOUR + 1);
    const [first, second] = (await ranked(T0 + 2 * HOUR)).body.entries;
    // Four stars is +20%, so the veteran earned those levels 1.2 times as fast.
    expect([first.name, second.name]).toEqual(["Newcomer", "Veteran"]);
    expect(second.xp).toBe(Math.floor((xpTo(14) - xpTo(12)) / 1.2 / 1.05));
    expect(first.xp).toBe(Math.floor((xpTo(14) - xpTo(12)) / 1.05));
  });

  it("gives nothing for a lower standing and keeps what was earned", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, alias: "Fader", prestige: 0, level: 12 }, T0);
    await put(me, { character: id, alias: "Fader", prestige: 0, level: 14 }, T0 + HOUR);
    const before = (await rowOf(id))!.season_xp;
    await put(me, { character: id, alias: "Fader", prestige: 0, level: 10 }, T0 + 2 * HOUR);
    expect((await rowOf(id))!.season_xp).toBe(before);
  });

  it("tiers by total, with the top tier for the first ten past the last threshold", async () => {
    const rows = [seed(20, 0), seed(21, 9999), seed(22, 10000), seed(23, 40000), seed(24, 120000)];
    for (let i = 1; i <= 12; i++) rows.push(seed(i, 400000 - i));
    await env.DB.batch(rows);
    const list = (await ranked(T0, characterId(12))).body;
    expect(list.total).toBe(16);
    expect(list.entries.map((e: any) => e.tier)).toEqual([5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 4, 4, 3, 2, 1, 0]);
    expect(list.you).toMatchObject({ rank: 12, tier: 4 });
    expect((await ranked(T0, characterId(20))).body.you).toMatchObject({ rank: null, xp: 0, tier: 0 });
  });

  it("ranks the earlier of two equal totals higher", async () => {
    await env.DB.batch([seed(1, 5000, T0 + 60, "Later"), seed(2, 5000, T0, "Earlier")]);
    expect((await ranked(T0 + 60)).body.entries.map((e: any) => e.name)).toEqual(["Earlier", "Later"]);
  });

  it("closes a season: final places are kept and everyone starts again", async () => {
    const me = await newInstall();
    const id = characterId(50);
    await put(me, { character: id, alias: "Mine", prestige: 0, level: 12 }, T0);
    await putWith(unpaced, me, { character: id, alias: "Mine", prestige: 0, level: 30 }, T0 + 6 * HOUR);
    const rows = [];
    for (let i = 1; i <= 10; i++) rows.push(seed(i, 400000 - i));
    await env.DB.batch(rows);

    const december = T0 + 30 * DAY;
    // Before anything is written in the new month, the new season's board is simply empty.
    expect((await ranked(december, id)).body).toMatchObject({ season: season + 1, entries: [], you: { rank: null, xp: 0 } });

    const first = await put(me, { character: id, alias: "Mine", prestige: 0, level: 31 }, december);
    expect(first.body).toMatchObject({ seasonXp: Math.floor((xpTo(31) - xpTo(30)) / 1.1), tier: 0, lastTier: 1 });
    const mine = (await rowOf(id))!;
    expect([mine.season, mine.last_season, mine.last_rank]).toEqual([season + 1, season, 11]);
    const top = (await rowOf(characterId(1)))!;
    expect([top.season, top.season_xp, top.last_rank, top.last_xp]).toEqual([season + 1, 0, 1, 399999]);

    const list = (await ranked(december, id)).body;
    expect(list.entries.map((e: any) => e.name)).toEqual(["Mine"]);
    expect(list.last).toEqual({ tier: 1, rank: 11 });
    expect((await ranked(december, characterId(1))).body.last).toEqual({ tier: 5, rank: 1 });

    // Closing again changes nothing, and a season that was sat out isn't "last season".
    await closeSeasons(env, season + 1);
    expect((await rowOf(characterId(1)))!.last_rank).toBe(1);
    expect((await ranked(december + 40 * DAY, characterId(1))).body.last).toBeUndefined();
  });

  it("shows no identifiers", async () => {
    await env.DB.batch([seed(1, 5000)]);
    const text = JSON.stringify((await ranked(T0, characterId(1))).body);
    for (const secret of ["character", "owner_key", "allowance", characterId(1)]) expect(text).not.toContain(secret);
  });
});

describe("GET /v1/search", () => {
  it("finds names and aliases anywhere on the board, with their ranks", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), alias: "HighPrestige", prestige: 2, level: 5 }, T0);
    await put(me, { character: characterId(2), name: "Rayla Petal", world: "Balmung", prestige: 1, level: 40 }, T0);
    await put(me, { character: characterId(3), alias: "Rayla Velvet", prestige: 0, level: 9 }, T0);
    await put(me, { character: characterId(4), alias: "Gone", prestige: 0, level: 3 }, T0);
    await del(me, characterId(4), T0);
    expect((await find("rayla", T0)).body.entries).toEqual([
      { rank: 2, name: "Rayla Petal", world: "Balmung", prestige: 1, level: 40 },
      { rank: 3, name: "Rayla Velvet", alias: true, prestige: 0, level: 9 },
    ]);
    expect((await find("PRESTIGE", T0)).body.entries.map((e: any) => e.rank)).toEqual([1]);
    expect((await find("gone", T0)).body.entries).toEqual([]);
    // A world isn't searched, and nothing but the shown rows comes back.
    expect((await find("Balmung", T0)).body.entries).toEqual([]);
    expect(JSON.stringify((await find("rayla", T0)).body)).not.toContain(characterId(2));
  });

  it("treats wildcards as plain text and refuses what no name could contain", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), alias: "night_bloom", prestige: 0, level: 5 }, T0);
    await put(me, { character: characterId(2), alias: "nightXbloom", prestige: 0, level: 5 }, T0);
    expect((await find("t_b", T0)).body.entries.map((e: any) => e.name)).toEqual(["night_bloom"]);
    for (const bad of ["a", "%%", "a".repeat(25), "  ", "name@world"]) expect((await find(bad, T0)).body.error).toBe("invalid");
  });

  it("returns at most 20", async () => {
    const rows = [];
    for (let i = 1; i <= 30; i++)
      rows.push(env.DB.prepare(
        "INSERT INTO entries (character, alias, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key) VALUES (?1, ?2, 0, 5, 0, ?3, ?3, 0, 'k')",
      ).bind(characterId(i), `Player${i}`, T0 + i));
    await env.DB.batch(rows);
    const found = (await find("player", T0)).body.entries;
    expect(found).toHaveLength(20);
    expect(found[19].rank).toBe(20);
  });
});

describe("flood limit and logs", () => {
  afterEach(() => vi.restoreAllMocks());

  it("refuses past the limit without touching the database", async () => {
    const noDatabase = {
      ...env,
      LIMITER: { limit: async () => ({ success: false }) },
      DB: new Proxy({}, { get: () => { throw new Error("the database was used"); } }),
    } as unknown as Env;
    const response = await handle(new Request("https://board.test/v1/board"), noDatabase, T0);
    expect(response.status).toBe(429);
    expect(await response.json()).toEqual({ error: "too_many" });
  });

  it("limits one address and not another", async () => {
    const from = (address: string) => handle(new Request("https://board.test/v1/board", { headers: { "cf-connecting-ip": address } }), { ...env, LISTS: "open" }, T0);
    let refused = 0;
    for (let i = 0; i < 40; i++) if ((await from("203.0.113.9")).status === 429) refused++;
    expect(refused).toBeGreaterThan(0);
    expect((await from("203.0.113.10")).status).toBe(200);
  });

  it("logs no shown name, key or character", async () => {
    const lines: string[] = [];
    vi.spyOn(console, "log").mockImplementation((...args: unknown[]) => { lines.push(args.join(" ")); });
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    await put(me, { character: characterId(1), ...real, prestige: 9, level: 5 }, T0);
    await put(me, { character: characterId(2), alias: "Another  Player", prestige: 0, level: 5 }, T0);
    await handle(await signed(me, "PUT", { character: characterId(3) }, T0, { timestamp: 1 }), env, T0);
    expect(lines.length).toBeGreaterThan(0);
    for (const line of lines)
      for (const secret of ["Rayla", "Balmung", "Another", characterId(1), me.keyId]) expect(line).not.toContain(secret);
  });
});

describe("XP inside the level", () => {
  it("counts for the season as it's earned, not only on a level", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, ...real, prestige: 0, level: 5, xp: 10 }, T0);
    expect((await put(me, { character: id, ...real, prestige: 0, level: 5, xp: 70 }, T0 + HOUR)).body).toMatchObject({ seasonXp: 60 });
    // Into the next level: what was left of this one, plus what's in the new one.
    const left = xpTo(6) - xpTo(5) - 70;
    expect((await put(me, { character: id, ...real, prestige: 0, level: 6, xp: 15 }, T0 + 2 * HOUR)).body).toMatchObject({ seasonXp: 60 + left + 15 });
    expect((await rowOf(id))!.xp).toBe(15);
  });

  it("keeps counting past level 100, and gives nothing for the prestige itself", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, ...real, prestige: 0, level: 100, xp: 0 }, T0);
    expect((await putWith(unpaced, me, { character: id, ...real, prestige: 0, level: 101, xp: 3000 }, T0 + 2 * HOUR)).body.seasonXp).toBe(10000);
    const before = (await rowOf(id))!.season_xp;
    expect((await put(me, { character: id, ...real, prestige: 1, level: 1, xp: 0 }, T0 + 3 * HOUR)).status).toBe(200);
    expect((await rowOf(id))!.season_xp).toBe(before);
    // From the first star on, XP counts without the star's 5%.
    expect((await put(me, { character: id, ...real, prestige: 1, level: 1, xp: 105 }, T0 + 4 * HOUR)).body.seasonXp).toBe(10100);
  });
});

describe("a board for each difficulty", () => {
  const join = async (n: number, alias: string, difficulty: string | undefined, level: number) => {
    const install = await newInstall();
    await put(install, { character: characterId(n), alias, prestige: 0, level, ...(difficulty ? { difficulty } : {}) }, T0);
    return install;
  };
  const names = (list: any) => list.entries.map((e: any) => e.name);
  const get = async (path: string) => {
    const response = await handle(new Request("https://board.test" + path, { headers: { "cf-connecting-ip": crypto.randomUUID() } }), { ...env, LISTS: "open" }, T0);
    return (await response.json()) as any;
  };

  it("lists and ranks each difficulty apart", async () => {
    await join(1, "HardOne", "hard", 30);
    await join(2, "HardTwo", "hard", 20);
    await join(3, "Relaxed", "relaxed", 90);
    await join(4, "Plain", undefined, 50);

    const hard = await get("/v1/board?difficulty=hard");
    expect([hard.difficulty, hard.total, names(hard)]).toEqual(["hard", 2, ["HardOne", "HardTwo"]]);
    expect(names(await get("/v1/board?difficulty=relaxed"))).toEqual(["Relaxed"]);
    expect(names(await get("/v1/board"))).toEqual(["Plain"]);

    // Asked for with a character and no difficulty, it's that character's own board, with their rank on it.
    const mine = await get("/v1/board?character=" + characterId(2));
    expect([mine.difficulty, mine.yours, mine.you.rank]).toEqual(["hard", "hard", 2]);
    // Looking at another difficulty's board, they have no rank there.
    const other = await get("/v1/board?difficulty=relaxed&character=" + characterId(2));
    expect([other.difficulty, other.yours, other.you]).toEqual(["relaxed", "hard", undefined]);
  });

  it("searches one difficulty, with the rank on it", async () => {
    await join(1, "Velvet Hard", "hard", 30);
    await join(2, "Velvet Relaxed", "relaxed", 90);
    const found = await get("/v1/search?q=velvet&difficulty=hard");
    expect(found.entries).toEqual([{ rank: 1, name: "Velvet Hard", alias: true, prestige: 0, level: 30 }]);
  });

  it("has a season board and top places for each", async () => {
    const seedOn = (n: number, difficulty: string, xp: number) => env.DB.prepare(
      "INSERT INTO entries (character, alias, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key, season, season_xp, season_at, difficulty)"
      + " VALUES (?1, ?2, 0, 5, 0, ?3, ?3, 0, 'k', ?4, ?5, ?3, ?6)",
    ).bind(characterId(n), `P${n}`, T0, seasonOf(T0), xp, difficulty);
    await env.DB.batch([seedOn(1, "hard", 350000), seedOn(2, "hard", 500), seedOn(3, "relaxed", 900000)]);

    const hard = await get("/v1/ranked?difficulty=hard&character=" + characterId(2));
    expect([hard.total, names(hard), hard.entries[0].tier, hard.you.rank]).toEqual([2, ["P1", "P2"], 5, 2]);
    const relaxed = await get("/v1/ranked?difficulty=relaxed&character=" + characterId(2));
    expect([names(relaxed), relaxed.you]).toEqual([["P3"], undefined]);

    // At the season's end each keeps its place on its own difficulty.
    await closeSeasons(env, seasonOf(T0) + 1);
    expect([(await rowOf(characterId(1)))!.last_rank, (await rowOf(characterId(3)))!.last_rank]).toEqual([1, 1]);
  });
});

describe("members-only lists", () => {
  it("serves the lists to a key that holds a listed entry and to nobody else", async () => {
    const me = await newInstall();
    const stranger = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    for (const path of ["/v1/board", "/v1/ranked", "/v1/search?q=rayla"]) {
      expect((await read(me, path, T0)).status).toBe(200);
      expect((await read(stranger, path, T0)).body).toEqual({ error: "unauthorized" });
      expect((await handle(new Request("https://board.test" + path), env, T0)).status).toBe(401);
    }
    expect((await read(me, "/v1/board?character=" + characterId(1), T0)).body.you.rank).toBe(1);
  });

  it("stops serving them to a player who left", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    await del(me, characterId(1), T0 + HOUR);
    expect((await read(me, "/v1/board", T0 + HOUR)).status).toBe(401);
  });

  it("tells a wrong clock the time", async () => {
    const me = await newInstall();
    await put(me, { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await read(me, "/v1/board", T0, T0 + HOUR)).body).toEqual({ error: "clock", now: T0 });
  });
});

describe("a real name and an alias that copies it", () => {
  it("takes the alias entry off the board when the character joins", async () => {
    const squatter = await newInstall();
    const owner = await newInstall();
    await put(squatter, { character: characterId(1), alias: "rayla petal", prestige: 0, level: 9 }, T0);
    expect((await put(owner, { character: characterId(2), ...real, prestige: 0, level: 5 }, T0)).status).toBe(200);
    const list = (await board(T0)).body;
    expect(list.entries.map((e: any) => e.name)).toEqual(["Rayla Petal"]);
    expect((await rowOf(characterId(1)))!.deleted_at).toBe(T0);
    // The squatter's plugin hears about it the next time it sends, and can't have the alias back.
    expect((await put(squatter, { character: characterId(1), alias: "rayla petal", prestige: 0, level: 9 }, T0 + HOUR)).body.error).toBe("taken");
    expect((await put(squatter, { character: characterId(1), alias: "Someone Else", prestige: 0, level: 9 }, T0 + HOUR)).status).toBe(200);
  });
});

describe("daily season cap", () => {
  it("gives no more season XP in a day than the cap, and starts again the next day", async () => {
    const me = await newInstall();
    const id = characterId(1);
    const capped = { ...env, SEASON_DAILY_XP: "1000" };
    const send = async (level: number, now: number) =>
      (await (await handle(await signed(me, "PUT", { character: id, ...real, prestige: 0, level }, now), capped, now)).json()) as any;
    await send(5, T0);
    expect((await send(12, T0 + HOUR)).seasonXp).toBe(1000);
    expect((await send(14, T0 + 2 * HOUR)).seasonXp).toBe(1000);
    expect((await send(16, T0 + DAY)).seasonXp).toBe(2000);
  });
});

describe("season XP after leaving", () => {
  it("doesn't count what was earned while off the board", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, ...real, prestige: 0, level: 5 }, T0);
    await del(me, id, T0 + HOUR);
    expect((await put(me, { character: id, ...real, prestige: 0, level: 20 }, T0 + DAY)).body).toMatchObject({ ok: true, seasonXp: 0 });
    expect((await put(me, { character: id, ...real, prestige: 0, level: 21 }, T0 + DAY + HOUR)).body.seasonXp).toBeGreaterThan(0);
  });
});

describe("online count", () => {
  const id = (n: number) => n.toString(16).padStart(32, "0");

  it("counts each session once", async () => {
    expect((await here(id(1), T0)).body).toEqual({ online: 1 });
    expect((await here(id(1), T0 + 600)).body).toEqual({ online: 1 });
    expect((await here(id(2), T0 + 600)).body).toEqual({ online: 2 });
  });

  it("forgets a session after 15 minutes", async () => {
    await here(id(1), T0);
    expect((await here(id(2), T0 + 901)).body).toEqual({ online: 1 });
  });

  it("stops counting a session that says it's gone", async () => {
    await here(id(1), T0);
    await here(id(2), T0);
    const gone = await handle(new Request("https://board.test/v1/presence", {
      method: "DELETE", body: JSON.stringify({ id: id(1) }), headers: { "cf-connecting-ip": "198.51.100.7" },
    }), env, T0);
    expect(gone.status).toBe(200);
    expect((await here(id(2), T0 + 60)).body).toEqual({ online: 1 });
  });

  it("refuses anything but a random id", async () => {
    for (const bad of ["Rayla Velvet", "", 7, id(1) + "0", id(1).toUpperCase().replace("0", "G")])
      expect((await here(bad, T0)).status).toBe(400);
  });

  it("drops old sessions in the daily job", async () => {
    await here(id(1), T0);
    await purgeDeleted(env, T0 + 2 * DAY);
    const row = await env.DB.prepare("SELECT COUNT(*) AS n FROM presence").first<{ n: number }>();
    expect(row?.n).toBe(0);
  });
});

describe("backups", () => {
  const id = (n: number) => n.toString(16).padStart(64, "0");
  const data = "A".repeat(200);
  const call = async (method: string, backupId: string, body?: string, now = T0, address = "198.51.100.1", with_: Partial<Env> = {}) => {
    const response = await handle(new Request("https://board.test/v1/backup", {
      method, body, headers: { "x-backup-id": backupId, "cf-connecting-ip": address },
    }), { ...env, ...with_ }, now);
    return { status: response.status, body: (await response.json()) as any };
  };

  it("stores, returns, replaces and deletes what it's given", async () => {
    expect((await call("GET", id(1))).status).toBe(404);
    expect((await call("PUT", id(1), data)).body).toEqual({ ok: true, updatedAt: T0 });
    expect((await call("GET", id(1))).body).toEqual({ data, updatedAt: T0 });
    await call("PUT", id(1), "B".repeat(300), T0 + HOUR);
    expect((await call("GET", id(1))).body).toEqual({ data: "B".repeat(300), updatedAt: T0 + HOUR });
    expect((await call("GET", id(2))).status).toBe(404);
    expect((await call("DELETE", id(1))).status).toBe(200);
    expect((await call("GET", id(1))).status).toBe(404);
  });

  it("refuses a bad id, readable text and anything too big", async () => {
    expect((await call("PUT", "nope", data)).status).toBe(400);
    expect((await call("PUT", id(1), JSON.stringify({ level: 5, name: "Rayla Petal", pad: "x".repeat(40) }))).status).toBe(400);
    expect((await call("PUT", id(1), "A".repeat(90001))).status).toBe(400);
    expect((await call("PUT", id(1), "A".repeat(90000))).status).toBe(200);
  });

  it("lets one address make a few backups a day and not more", async () => {
    for (let n = 1; n <= 5; n++) expect((await call("PUT", id(n), data)).status).toBe(200);
    expect((await call("PUT", id(6), data)).body).toEqual({ error: "too_many" });
    // Writing the ones it has is still fine, another address isn't held back, and tomorrow starts again.
    expect((await call("PUT", id(1), data)).status).toBe(200);
    expect((await call("PUT", id(6), data, T0, "198.51.100.2")).status).toBe(200);
    expect((await call("PUT", id(7), data, T0 + DAY)).status).toBe(200);
  });

  it("refuses new backups when it's full, and still takes old ones", async () => {
    await call("PUT", id(1), data);
    expect((await call("PUT", id(2), data, T0, "198.51.100.1", { BACKUP_MAX_COUNT: "1" })).body).toEqual({ error: "full" });
    expect((await call("PUT", id(1), data, T0, "198.51.100.1", { BACKUP_MAX_COUNT: "1" })).status).toBe(200);
  });

  it("drops a backup nobody refreshed for a year, and old counts", async () => {
    await call("PUT", id(1), data);
    await call("PUT", id(2), data, T0 + 200 * DAY);
    await purgeDeleted(env, T0 + 366 * DAY);
    expect((await call("GET", id(1), undefined, T0 + 366 * DAY)).status).toBe(404);
    expect((await call("GET", id(2), undefined, T0 + 366 * DAY)).status).toBe(200);
    expect((await env.DB.prepare("SELECT COUNT(*) AS n FROM backup_use").first<{ n: number }>())?.n).toBe(0);
  });

  it("never logs the id", async () => {
    const lines: string[] = [];
    vi.spyOn(console, "log").mockImplementation((...args: unknown[]) => { lines.push(args.join(" ")); });
    await call("PUT", id(1), "not base64 !!" + "x".repeat(40));
    expect(lines.length).toBeGreaterThan(0);
    for (const line of lines) expect(line).not.toContain(id(1));
  });
});

describe("review fixes", () => {
  it("answers about an entry only to the key that owns it", async () => {
    const me = await newInstall();
    const other = await newInstall();
    await put(me, { character: characterId(1), alias: "Quiet One", prestige: 0, level: 5 }, T0);
    await put(other, { character: characterId(2), ...real, prestige: 0, level: 3 }, T0);
    for (const path of ["/v1/board", "/v1/ranked"]) {
      const asked = (await read(other, path + "?character=" + characterId(1), T0)).body;
      expect(asked.you).toBeUndefined();
      expect(asked.yours).toBeUndefined();
      expect((await read(me, path + "?character=" + characterId(1), T0)).body.you.name).toBe("Quiet One");
    }
  });

  it("leaves an alias alone when the name that copies it turns out to be taken", async () => {
    const holder = await newInstall();
    const aliased = await newInstall();
    const late = await newInstall();
    await put(aliased, { character: characterId(1), alias: "Rayla Petal", prestige: 0, level: 5 }, T0);
    // Put in directly: a name that is on the board although an alias copies it.
    await env.DB.prepare(
      "INSERT INTO entries (character, name, world, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key) VALUES (?1, 'Rayla Petal', 'Balmung', 0, 5, 0, ?2, ?2, 0, ?3)",
    ).bind(characterId(2), T0, holder.keyId).run();
    expect((await put(late, { character: characterId(3), ...real, prestige: 0, level: 2 }, T0)).body).toEqual({ error: "taken" });
    expect((await rowOf(characterId(1)))!.alias).toBe("Rayla Petal");
  });

  it("starts the season over on another difficulty", async () => {
    const me = await newInstall();
    const id = characterId(1);
    await put(me, { character: id, ...real, prestige: 0, level: 5, difficulty: "relaxed" }, T0);
    await put(me, { character: id, ...real, prestige: 0, level: 6, difficulty: "relaxed" }, T0 + HOUR);
    expect((await rowOf(id))!.season_xp).toBeGreaterThan(0);
    expect((await put(me, { character: id, ...real, prestige: 0, level: 6, difficulty: "hard" }, T0 + 2 * HOUR)).body.seasonXp).toBe(0);
    expect((await rowOf(id))!.season_xp).toBe(0);
  });

  it("doesn't read a body that says it's too big", async () => {
    const request = new Request("https://board.test/v1/presence", { method: "PUT", body: "{}", headers: { "content-length": "5000000", "cf-connecting-ip": "9.9.9.9" } });
    expect((await handle(request, env, T0)).status).toBe(400);
  });

  it("stops on a mistyped setting", async () => {
    const me = await newInstall();
    const request = await signed(me, "PUT", { character: characterId(1), ...real, prestige: 0, level: 5 }, T0);
    expect((await handle(request, { ...env, RATE_XP_PER_HOUR: "12k" } as Env, T0)).status).toBe(500);
    expect(await rowOf(characterId(1))).toBeNull();
  });
});

describe("season XP for time played", () => {
  const at = (level: number, xp: number) => ({ character: characterId(1), ...real, prestige: 0, level, xp });

  it("gives no more in one update than a few minutes can hold, however long the gap", async () => {
    const me = await newInstall();
    await put(me, at(100, 0), T0);
    // A whole day away, then 26,000 at once: only what the bucket holds counts.
    expect((await put(me, at(102, 6000), T0 + DAY)).body.seasonXp).toBe(2500);
    // Five minutes later the clock has allowed 833 more, and no more than that.
    expect((await put(me, at(103, 6000), T0 + DAY + 300)).body.seasonXp).toBe(3333);
  });

  it("paces each difficulty by how fast its XP comes in", async () => {
    for (const [n, difficulty, most] of [[2, "relaxed", 3750], [3, "hard", 1750]] as const) {
      const me = await newInstall();
      const one = (level: number) => ({ character: characterId(n), alias: "Pace " + difficulty, prestige: 0, level, xp: 0, difficulty });
      await put(me, one(100), T0);
      expect((await put(me, one(103), T0 + DAY)).body.seasonXp).toBe(most);
    }
  });

  it("counts steady play in full", async () => {
    const me = await newInstall();
    await put(me, at(100, 0), T0);
    // 910 XP every five minutes is 700 of season XP without the level bonus: 8,400 an hour.
    for (let i = 1; i <= 12; i++) expect((await put(me, at(100 + Math.floor((i * 910) / 10000), (i * 910) % 10000), T0 + i * 300)).status).toBe(200);
    expect(Math.round((await rowOf(characterId(1)))!.season_xp)).toBe(8400);
    const row = (await rowOf(characterId(1)))!;
    expect([row.season_days, row.season_hot, row.season_writes]).toEqual([1, 0, 12]);
  });

  it("makes a long day worth less by the hour, and notes it", async () => {
    const me = await newInstall();
    const steps = { SEASON_DAILY_STEPS: "1000,2000", SEASON_DAILY_XP: "4000" };
    await putWith(steps, me, at(100, 0), T0);
    // 1,300 XP is 1,000 for the season: the first counts whole, the second half, the next two a quarter.
    const totals = [];
    for (let i = 1; i <= 5; i++) totals.push((await putWith(steps, me, at(100, i * 1300), T0 + i * 600)).body.seasonXp);
    expect(totals).toEqual([1000, 1500, 1750, 2000, 2000]);
    expect((await rowOf(characterId(1)))!.season_hot).toBe(1);
  });

  it("counts a write just after midnight for the month that ended", async () => {
    const me = await newInstall();
    const december = Math.floor(Date.parse("2027-12-01T00:00:00Z") / 1000);
    await put(me, at(100, 0), december - 600);
    expect((await put(me, at(100, 1300), december + 120)).body.seasonXp).toBe(1000);
    expect((await rowOf(characterId(1)))!.season).toBe(seasonOf(december) - 1);
    // Past the first ten minutes the old month is closed, with that XP in it.
    expect((await put(me, at(100, 2600), december + 900)).body).toMatchObject({ seasonXp: 1000, lastTier: 0 });
    expect((await rowOf(characterId(1)))!.last_xp).toBe(1000);
  });
});

describe("online count from one address", () => {
  const id = (n: number) => n.toString(16).padStart(32, "0");

  it("counts six sessions and no more, and keeps the ones it has", async () => {
    for (let n = 1; n <= 9; n++) await here(id(n), T0, "203.0.113.5");
    expect((await here(id(1), T0 + 60, "203.0.113.5")).body).toEqual({ online: 6 });
    expect((await here(id(10), T0 + 60, "203.0.113.6")).body).toEqual({ online: 7 });
    // When some of the six have gone quiet, another takes a place.
    await here(id(2), T0 + 800, "203.0.113.5");
    await here(id(3), T0 + 800, "203.0.113.5");
    expect((await here(id(11), T0 + 970, "203.0.113.5")).body).toEqual({ online: 3 });
  });
});

describe("how many entries", () => {
  it("lets one address add a few new entries a day and not more", async () => {
    const me = await newInstall();
    const add = (n: number, now: number) => signed(me, "PUT", { character: characterId(n), alias: "Filler " + n, prestige: 0, level: 2 }, now, { address: "203.0.113.77" });
    for (let n = 1; n <= 5; n++) expect((await handle(await add(n, T0), env, T0)).status).toBe(200);
    expect(await (await handle(await add(6, T0), env, T0)).json()).toEqual({ error: "too_many" });
    expect(await rowOf(characterId(6))).toBeNull();
    // One it already has is updated as before, and tomorrow there is room again.
    expect((await handle(await add(1, T0 + 60), env, T0 + 60)).status).toBe(200);
    expect((await handle(await add(6, T0 + DAY), env, T0 + DAY)).status).toBe(200);
  });

  it("lets one key hold only so many entries", async () => {
    const me = await newInstall();
    const rows = [];
    for (let n = 1; n <= 40; n++) rows.push(env.DB.prepare(
      "INSERT INTO entries (character, alias, prestige, level, total_xp, reached_at, updated_at, allowance, owner_key) VALUES (?1, ?2, 0, 2, 0, ?3, ?3, 0, ?4)",
    ).bind(characterId(100 + n), "Held " + n, T0, me.keyId));
    await env.DB.batch(rows);
    expect((await put(me, { character: characterId(1), alias: "One More", prestige: 0, level: 2 }, T0)).body).toEqual({ error: "too_many" });
    expect((await put(me, { character: characterId(101), alias: "Held 1", prestige: 0, level: 3 }, T0 + HOUR)).status).toBe(200);
  });
});
