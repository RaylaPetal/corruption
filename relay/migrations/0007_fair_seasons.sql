-- Season XP is given for time actually played: season_bucket is what an entry may be given right now, filling by the
-- clock and holding a few minutes' worth. The three counts are for the maintainer, to look at an entry whose season
-- seems too good: days it earned on, days it went past the last daily step, and updates that earned something.
ALTER TABLE entries ADD COLUMN season_bucket REAL NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN season_days INTEGER NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN season_hot INTEGER NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN season_writes INTEGER NOT NULL DEFAULT 0;

-- A hash of the address and the day, so one address can only count for a few sessions. Gone with the row in a day.
ALTER TABLE presence ADD COLUMN who TEXT;
CREATE INDEX presence_who ON presence (who, seen);
