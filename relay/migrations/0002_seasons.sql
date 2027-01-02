-- Ranked seasons. A season is a calendar month in UTC, numbered year * 12 + month - 1. season_xp is what the entry
-- has earned in its season, with the prestige bonus taken out, and season_at is when it last grew (the earlier of two
-- equal totals ranks higher). When a season ends, its total and final place move to the last_ columns.
ALTER TABLE entries ADD COLUMN season INTEGER NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN season_xp REAL NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN season_at INTEGER NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN last_season INTEGER;
ALTER TABLE entries ADD COLUMN last_xp REAL;
ALTER TABLE entries ADD COLUMN last_rank INTEGER;

CREATE INDEX entries_season ON entries (season, season_xp DESC, season_at ASC, character ASC) WHERE deleted_at IS NULL;
