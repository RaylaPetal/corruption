// The rules that decide what the relay accepts. Pure functions: no database, no clock of their own.

/** The relay's own copy of the plugin's level curve. The plugin's balance.json is never trusted. */
export const LEVEL_CAP = 100;
/** Levels go on past the one prestige opens at, each for this much. */
export const XP_PER_LEVEL_PAST_CAP = 10000;
export const MAX_LEVEL = 100000;
export const MAX_PRESTIGE = 999;

/** Whole XP to go from `level` to the next. Same as Progression.XpToNext with the shipped balance. */
export function xpToNext(level: number): number {
  return level >= LEVEL_CAP ? XP_PER_LEVEL_PAST_CAP : Math.round(100 + 10 * Math.pow(level, 1.5));
}

/** XP to reach `level` from level 1. */
export function xpTo(level: number): number {
  let total = 0;
  for (let l = 1; l < Math.min(level, LEVEL_CAP); l++) total += xpToNext(l);
  return total + Math.max(0, level - LEVEL_CAP) * XP_PER_LEVEL_PAST_CAP;
}

/** Everything a standing stands for, as one number. Each star is one climb to the level prestige opens at. */
export function totalXp(prestige: number, level: number, xp = 0): number {
  return prestige * xpTo(LEVEL_CAP) + xpTo(level) + xp;
}

/** `xp` is the XP inside the level: a whole number below what the level takes. */
export function isStanding(prestige: unknown, level: unknown, xp: unknown = 0): boolean {
  return Number.isInteger(prestige) && Number.isInteger(level) && Number.isInteger(xp)
    && (prestige as number) >= 0 && (prestige as number) <= MAX_PRESTIGE
    && (level as number) >= 1 && (level as number) <= MAX_LEVEL
    && (xp as number) >= 0 && (xp as number) < xpToNext(level as number);
}

export const DIFFICULTIES = ["relaxed", "normal", "hard"] as const;
export type Difficulty = (typeof DIFFICULTIES)[number];

/** How fast XP comes in on each difficulty next to normal, as the plugin has it. The season's pace limit follows it. */
export const DIFFICULTY_PACE: Record<Difficulty, number> = { relaxed: 1.5, normal: 1, hard: 0.7 };

export function isDifficulty(value: unknown): value is Difficulty {
  return typeof value === "string" && (DIFFICULTIES as readonly string[]).includes(value);
}

const NAME_PART = "[A-Za-z][A-Za-z'\\-]{1,14}";
const NAME = new RegExp(`^${NAME_PART} ${NAME_PART}$`);
const WORLD = /^[A-Za-z]{2,20}$/;
const ALIAS = /^[A-Za-z0-9_'-]+( [A-Za-z0-9_'-]+)*$/;
export const ALIAS_MIN = 3;
export const ALIAS_MAX = 24;

/** A game character name: two words. */
export function isCharacterName(name: unknown): name is string {
  return typeof name === "string" && NAME.test(name);
}

export function isWorld(world: unknown): world is string {
  return typeof world === "string" && WORLD.test(world);
}

/** Words of letters, digits, hyphens, underscores and apostrophes, one space between them. It may look like a full name. */
export function isAlias(alias: unknown): alias is string {
  return typeof alias === "string" && alias.length >= ALIAS_MIN && alias.length <= ALIAS_MAX && ALIAS.test(alias);
}

/** What can be searched for: 2 to 24 characters that a shown name could contain. */
export function isSearch(text: unknown): text is string {
  return typeof text === "string" && text.length >= 2 && text.length <= ALIAS_MAX && /^[A-Za-z0-9_' -]+$/.test(text) && text.trim().length >= 2;
}

/** A LIKE pattern that finds the text anywhere, with its own wildcards made literal. */
export function searchPattern(text: string): string {
  return "%" + text.trim().toLowerCase().replace(/[\\%_]/g, (c) => "\\" + c) + "%";
}

/** The value a 'name' row in the blocked table is compared with. */
export function nameKey(name: string | null, world: string | null, alias: string | null): string {
  return (alias ?? `${name}@${world}`).toLowerCase();
}

export function hasBlockedWord(alias: string, words: readonly string[]): boolean {
  const lower = alias.toLowerCase();
  return words.some((w) => w.length > 0 && lower.includes(w.toLowerCase()));
}

export interface Limits {
  /** XP the allowance grows by each hour of the clock. */
  rate: number;
  /** The most XP the allowance holds. */
  max: number;
  /** XP per hour since the epoch that a first standing may claim. */
  firstRate: number;
  /** The allowance a new entry starts with. */
  first: number;
  /** The plugin's first release, in seconds. */
  epoch: number;
}

export type Verdict = { ok: true; allowance: number } | { ok: false; retryAfter: number };

/** An update to a character the relay has a record of. Times in seconds. A refusal changes nothing. */
export function judgeUpdate(
  prevTotal: number, prevAllowance: number, prevUpdatedAt: number, newTotal: number, now: number, limits: Limits,
): Verdict {
  // What the clock has allowed since the last accepted update, and what of it the allowance holds.
  const earned = prevAllowance + (limits.rate * Math.max(0, now - prevUpdatedAt)) / 3600;
  const grown = Math.min(limits.max, earned);
  const gain = newTotal - prevTotal;
  // A lower standing is always accepted and gives nothing back.
  if (gain <= 0) return { ok: true, allowance: grown };
  if (gain <= grown) return { ok: true, allowance: grown - gain };
  // A gain bigger than the allowance can ever hold isn't refused for ever: it's accepted once the clock alone has
  // allowed all of it, and it leaves nothing over.
  if (gain > limits.max && gain <= earned) return { ok: true, allowance: 0 };
  return { ok: false, retryAfter: Math.max(1, Math.ceil(((gain - (gain > limits.max ? earned : grown)) / limits.rate) * 3600)) };
}

/** The first standing of a character the relay has no record of. It starts with a few hours of allowance. */
export function judgeFirst(total: number, now: number, limits: Limits): Verdict {
  const cap = (limits.firstRate * Math.max(0, now - limits.epoch)) / 3600;
  if (total <= cap) return { ok: true, allowance: Math.min(limits.max, limits.first) };
  return { ok: false, retryAfter: Math.max(1, Math.ceil(((total - cap) / limits.firstRate) * 3600)) };
}

// ── Ranked seasons ──────────────────────────────────────────────────────────

/** A calendar month in UTC, as one number that grows by one each month. `now` in seconds. */
export function seasonOf(now: number): number {
  const date = new Date(now * 1000);
  return date.getUTCFullYear() * 12 + date.getUTCMonth();
}

/** When a season ends, in seconds: the first moment of the next month. */
export function seasonEnd(season: number): number {
  return Math.floor(Date.UTC(Math.floor((season + 1) / 12), (season + 1) % 12, 1) / 1000);
}

/** The plugin's prestige bonus: 5% a star for the first ten. Season XP is counted without it. */
export function prestigeFactor(prestige: number): number {
  return 1 + 0.05 * Math.min(10, Math.max(0, prestige));
}

/** The plugin's bonus for the corruption tier a level is in: 5% a tier. Season XP is counted without it too. */
export function levelFactor(level: number): number {
  const tier = level < 10 ? 0 : level < 25 ? 1 : level < 40 ? 2 : level < 60 ? 3 : level < 80 ? 4 : level < 95 ? 5 : 6;
  return 1 + 0.05 * tier;
}

/** What a gain in total XP is worth in a season: the same for a new player and a veteran. */
export function seasonGain(gain: number, prestigeBefore: number, levelBefore = 1): number {
  return gain <= 0 ? 0 : gain / (prestigeFactor(prestigeBefore) * levelFactor(levelBefore));
}

/**
 * What a day's season XP counts for: all of it up to the first step, half of it up to the second, a quarter past
 * that. Playing more always gives more, and nobody gets far ahead on sheer hours, real or claimed.
 */
export function dayWorth(raw: number, steps: readonly number[]): number {
  const [full = Infinity, half = full] = steps;
  return Math.min(raw, full) + 0.5 * Math.max(0, Math.min(raw, half) - full) + 0.25 * Math.max(0, raw - Math.max(full, half));
}

/**
 * The tier for a season total: 0, then one more for each threshold reached. The tier above the last threshold is
 * only for the first `top` places among those who reached it; pass no rank to leave it out.
 */
export function tierOf(xp: number, thresholds: readonly number[], rank?: number | null, top = 0): number {
  let tier = 0;
  while (tier < thresholds.length && xp >= thresholds[tier]!) tier++;
  return tier === thresholds.length && rank != null && rank >= 1 && rank <= top ? tier + 1 : tier;
}
