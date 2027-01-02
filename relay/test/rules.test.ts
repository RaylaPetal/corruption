import { describe, expect, it } from "vitest";
import { keyIdOf, sha256Hex, signedText, verifySigned } from "../src/auth";
import {
  hasBlockedWord, isAlias, isCharacterName, isStanding, isWorld, judgeFirst, judgeUpdate, isDifficulty, levelFactor, prestigeFactor, seasonEnd, seasonGain, seasonOf, tierOf,
  totalXp, xpTo, type Limits,
} from "../src/rules";
import { newInstall } from "./helpers";

const limits: Limits = { rate: 12000, max: 450000, firstRate: 1500, first: 0, epoch: 0 };
const HOUR = 3600;

describe("level curve", () => {
  // The same numbers are pinned in the plugin's BoardScoreTests, so the two copies of the curve can't drift apart.
  it("matches the pinned totals", () => {
    expect(xpTo(1)).toBe(0);
    expect(xpTo(2)).toBe(110);
    expect(xpTo(50)).toBe(73855);
    expect(xpTo(100)).toBe(404916);
    expect(totalXp(1, 1)).toBe(404916);
    expect(totalXp(2, 50)).toBe(2 * 404916 + 73855);
  });

  it("bounds a standing", () => {
    expect(isStanding(0, 1)).toBe(true);
    expect(isStanding(999, 100)).toBe(true);
    // Levels go on past 100, each for the same 10,000.
    expect(isStanding(0, 250)).toBe(true);
    expect(isStanding(0, 100001)).toBe(false);
    expect(xpTo(103) - xpTo(100)).toBe(30000);
    expect(totalXp(0, 100, 0)).toBe(totalXp(1, 1, 0));
    // The XP inside the level: whole, and less than the level takes.
    expect(isStanding(0, 1, 109)).toBe(true);
    expect(isStanding(0, 1, 110)).toBe(false);
    expect(isStanding(0, 150, 9999)).toBe(true);
    expect(isStanding(0, 150, 10000)).toBe(false);
    expect(isStanding(0, 5, -1)).toBe(false);
    expect(isStanding(0, 5, 1.5)).toBe(false);
    expect(totalXp(0, 5, 40) - totalXp(0, 5)).toBe(40);
    expect(["relaxed", "normal", "hard", "Hard", "", 1].map(isDifficulty)).toEqual([true, true, true, false, false, false]);
    expect(isStanding(0, 0)).toBe(false);
    expect(isStanding(-1, 5)).toBe(false);
    expect(isStanding(1000, 5)).toBe(false);
    expect(isStanding(1.5, 5)).toBe(false);
    expect(isStanding("1", 5)).toBe(false);
  });
});

describe("shown names", () => {
  it("accepts a character name with a world", () => {
    expect(isCharacterName("Rayla Petal")).toBe(true);
    expect(isCharacterName("Y'shtola Rhul")).toBe(true);
    expect(isCharacterName("Rayla")).toBe(false);
    expect(isCharacterName("Rayla  Petal")).toBe(false);
    expect(isCharacterName("Rayla Petal Extra")).toBe(false);
    expect(isWorld("Balmung")).toBe(true);
    expect(isWorld("Bal mung")).toBe(false);
  });

  it("takes an alias of one or more words", () => {
    expect(isAlias("Nightbloom")).toBe(true);
    expect(isAlias("night_bloom-2")).toBe(true);
    expect(isAlias("Rayla Velvet")).toBe(true);
    expect(isAlias("Y'shtola the Third")).toBe(true);
    expect(isAlias("Two  Spaces")).toBe(false);
    expect(isAlias(" Leading")).toBe(false);
    expect(isAlias("Trailing ")).toBe(false);
    expect(isAlias("ab")).toBe(false);
    expect(isAlias("a".repeat(24))).toBe(true);
    expect(isAlias("a".repeat(25))).toBe(false);
    expect(isAlias("name@world")).toBe(false);
  });

  it("finds a blocked word anywhere, whatever the case", () => {
    expect(hasBlockedWord("xXBadWordXx", ["badword"])).toBe(true);
    expect(hasBlockedWord("Nightbloom", ["badword"])).toBe(false);
    expect(hasBlockedWord("Nightbloom", [])).toBe(false);
  });
});

describe("speed limit", () => {
  it("accepts an ordinary level up an hour later", () => {
    const verdict = judgeUpdate(xpTo(12), 0, 0, xpTo(13), HOUR, limits);
    expect(verdict).toEqual({ ok: true, allowance: 12000 - (xpTo(13) - xpTo(12)) });
  });

  it("refuses an edited save", () => {
    const verdict = judgeUpdate(totalXp(0, 12), 0, 0, totalXp(5, 1), 60, limits);
    expect(verdict.ok).toBe(false);
  });

  it("accepts the same gain once enough time has passed", () => {
    const gain = 24000;
    const refused = judgeUpdate(0, 0, 0, gain, HOUR, limits);
    expect(refused).toEqual({ ok: false, retryAfter: HOUR });
    expect(judgeUpdate(0, 0, 0, gain, HOUR + (refused as { retryAfter: number }).retryAfter, limits)).toEqual({ ok: true, allowance: 0 });
  });

  it("holds no more than the maximum after a long gap", () => {
    const twoMonths = 60 * 24 * HOUR;
    expect(judgeUpdate(0, 0, 0, 450000, twoMonths, limits)).toEqual({ ok: true, allowance: 0 });
    // A smaller gain leaves only what the allowance holds, not two months' worth.
    expect(judgeUpdate(0, 0, 0, 1000, twoMonths, limits)).toEqual({ ok: true, allowance: 449000 });
  });

  it("accepts a gain bigger than the maximum once the clock has allowed all of it", () => {
    const refused = judgeUpdate(0, 0, 0, 600000, 10 * HOUR, limits);
    expect(refused).toEqual({ ok: false, retryAfter: 40 * HOUR });
    expect(judgeUpdate(0, 0, 0, 600000, 50 * HOUR, limits)).toEqual({ ok: true, allowance: 0 });
  });

  it("accepts a lower standing and gives nothing back", () => {
    expect(judgeUpdate(totalXp(1, 50), 1000, 0, totalXp(0, 1), 0, limits)).toEqual({ ok: true, allowance: 1000 });
  });

  it("caps a first standing by the plugin's age", () => {
    const aYear = 365 * 24 * HOUR;
    expect(judgeFirst(totalXp(2, 40), aYear, limits)).toEqual({ ok: true, allowance: 0 });
    expect(judgeFirst(totalXp(500, 1), aYear, limits).ok).toBe(false);
    expect(judgeFirst(1501, HOUR, limits)).toEqual({ ok: false, retryAfter: 3 });
  });
});

describe("seasons", () => {
  const at = (iso: string) => Math.floor(Date.parse(iso) / 1000);
  const tiers = [10000, 40000, 120000, 300000];

  it("is a calendar month in UTC", () => {
    expect(seasonOf(at("2027-01-31T23:59:59Z"))).toBe(2027 * 12);
    expect(seasonOf(at("2027-02-01T00:00:00Z"))).toBe(2027 * 12 + 1);
    expect(seasonOf(at("2028-01-01T00:00:00Z")) - seasonOf(at("2027-12-31T23:59:59Z"))).toBe(1);
    expect(seasonEnd(2027 * 12)).toBe(at("2027-02-01T00:00:00Z"));
    expect(seasonEnd(2027 * 12 + 11)).toBe(at("2028-01-01T00:00:00Z"));
  });

  // Pinned in the plugin's BoardScoreTests against PrestigeRules.Factor with the shipped balance.
  it("takes the prestige bonus out", () => {
    expect([0, 3, 10, 12].map(prestigeFactor)).toEqual([1, 1.15, 1.5, 1.5]);
    expect(seasonGain(3000, 0)).toBe(3000);
    expect(seasonGain(3000, 10)).toBe(2000);
    expect(seasonGain(-500, 0)).toBe(0);
    // Nor the bonus of the corruption tier the level is in: 5% a tier, seven tiers.
    expect([1, 9, 10, 24, 25, 40, 60, 80, 95, 300].map(levelFactor)).toEqual([1, 1, 1.05, 1.05, 1.1, 1.15, 1.2, 1.25, 1.3, 1.3]);
    expect(seasonGain(3900, 0, 95)).toBe(3000);
    expect(seasonGain(3900, 10, 95)).toBeCloseTo(2000, 6);
  });

  it("tiers by thresholds, with the top tier by place", () => {
    expect([0, 9999, 10000, 40000, 120000, 299999, 300000].map((xp) => tierOf(xp, tiers))).toEqual([0, 0, 1, 2, 3, 3, 4]);
    expect(tierOf(300000, tiers, 10, 10)).toBe(5);
    expect(tierOf(300000, tiers, 11, 10)).toBe(4);
    expect(tierOf(299999, tiers, 1, 10)).toBe(3);
    expect(tierOf(300000, tiers, null, 10)).toBe(4);
  });
});

describe("signed writes", () => {
  const body = '{"a":1}';
  const path = "/v1/entry";
  const now = 1_700_000_000;

  // Pinned in the plugin's BoardRequestTests too.
  it("signs a fixed text", async () => {
    expect(await sha256Hex(body)).toBe("015abd7f5cc57a2dd94b7590f04ad8084273905ee33ec5cebeae62276a97f862");
    expect(await signedText("put", path, body, now))
      .toBe("PUT\n/v1/entry\n015abd7f5cc57a2dd94b7590f04ad8084273905ee33ec5cebeae62276a97f862\n1700000000");
    expect(await keyIdOf({ x: "a".repeat(43), y: "b".repeat(43) })).toBe(await sha256Hex(`P-256:${"a".repeat(43)}:${"b".repeat(43)}`));
  });

  async function headersFor(text: string, timestamp: number) {
    const install = await newInstall();
    const signature = await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, install.keys.privateKey, new TextEncoder().encode(text));
    const encoded = btoa(String.fromCharCode(...new Uint8Array(signature))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
    const headers = new Headers({ "x-board-key-id": install.keyId, "x-board-timestamp": String(timestamp), "x-board-signature": encoded });
    return { install, headers };
  }

  it("accepts a valid signature with a current timestamp", async () => {
    const { install, headers } = await headersFor(await signedText("PUT", path, body, now), now);
    expect(await verifySigned("PUT", path, headers, body, install.publicKey, now + 200)).toBe(install.keyId);
  });

  it("refuses a signature that doesn't match the content", async () => {
    const { install, headers } = await headersFor(await signedText("PUT", path, body, now), now);
    expect(await verifySigned("PUT", path, headers, '{"a":2}', install.publicKey, now)).toBeNull();
    expect(await verifySigned("DELETE", path, headers, body, install.publicKey, now)).toBeNull();
  });

  it("refuses an old timestamp", async () => {
    const { install, headers } = await headersFor(await signedText("PUT", path, body, now), now);
    expect(await verifySigned("PUT", path, headers, body, install.publicKey, now + HOUR)).toBeNull();
  });

  it("refuses a key that isn't the one named", async () => {
    const { headers } = await headersFor(await signedText("PUT", path, body, now), now);
    const other = await newInstall();
    expect(await verifySigned("PUT", path, headers, body, other.publicKey, now)).toBeNull();
  });
});

describe("a day's season XP", () => {
  it("counts in full, then half, then a quarter", async () => {
    const { dayWorth } = await import("../src/rules");
    const steps = [30000, 60000];
    expect(dayWorth(0, steps)).toBe(0);
    expect(dayWorth(30000, steps)).toBe(30000);
    expect(dayWorth(40000, steps)).toBe(35000);
    expect(dayWorth(60000, steps)).toBe(45000);
    expect(dayWorth(100000, steps)).toBe(55000);
  });
});
