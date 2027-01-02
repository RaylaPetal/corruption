-- The season XP an entry has been given on one UTC day (day = seconds / 86400), so a day can't give more than the
-- relay's daily cap. The index finds whether a key holds a listed entry, which the lists are served to.
ALTER TABLE entries ADD COLUMN day INTEGER NOT NULL DEFAULT 0;
ALTER TABLE entries ADD COLUMN day_xp REAL NOT NULL DEFAULT 0;

CREATE INDEX entries_owner ON entries (owner_key) WHERE deleted_at IS NULL;
