-- Backups of a character's progress. data is text the relay can't read: it's encrypted on the player's PC with a
-- key made from their backup code, and id is a hash of that code. Nothing here names a player or a character.
CREATE TABLE backups (
  id TEXT PRIMARY KEY,
  data TEXT NOT NULL,
  updated_at INTEGER NOT NULL
);
CREATE INDEX backups_updated ON backups (updated_at);

-- How many backups one address has made and written on one UTC day, to keep the storage from being filled.
-- who is a hash of the address and the day; rows are dropped the next day.
CREATE TABLE backup_use (
  day INTEGER NOT NULL,
  who TEXT NOT NULL,
  made INTEGER NOT NULL DEFAULT 0,
  writes INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (day, who)
) WITHOUT ROWID;
