export interface Env {
  DB: D1Database;
  LIMITER: RateLimit;
  RATE_XP_PER_HOUR: string;
  ALLOWANCE_MAX_XP: string;
  FIRST_RATE_XP_PER_HOUR: string;
  /** The allowance a new entry starts with, so a fast first session isn't held up. */
  FIRST_ALLOWANCE_XP: string;
  EPOCH: string;
  /** Season XP needed for each tier above the first, comma separated. */
  SEASON_TIERS: string;
  /** How many of those past the last threshold hold the top tier. */
  SEASON_TOP: string;
  /** The most season XP one entry is given in a UTC day. */
  SEASON_DAILY_XP: string;
  /** Season XP a day that counts in full, then the amount up to which it counts half; past that, a quarter. */
  SEASON_DAILY_STEPS: string;
  /** How fast an entry's season XP may come in on normal, by the clock, and the most that can be given in one update. Other difficulties scale both. */
  SEASON_RATE_XP_PER_HOUR: string;
  SEASON_BURST_XP: string;
  /** "members": the lists are served only to a key that holds a listed entry. "open": to anyone. */
  LISTS: string;
  /** The most backups the relay holds. New ones are refused past it. */
  BACKUP_MAX_COUNT: string;
}
