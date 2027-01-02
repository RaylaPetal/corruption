-- One row per character. Times are seconds since 1970. A row with deleted_at set is the nameless record kept for
-- 30 days after a player leaves, so leaving and joining again doesn't reset the speed limit; it is never listed.
CREATE TABLE entries (
  character TEXT PRIMARY KEY,
  name TEXT,
  world TEXT,
  alias TEXT,
  prestige INTEGER NOT NULL,
  level INTEGER NOT NULL,
  total_xp INTEGER NOT NULL,
  reached_at INTEGER NOT NULL,
  updated_at INTEGER NOT NULL,
  allowance REAL NOT NULL,
  owner_key TEXT,
  deleted_at INTEGER
) WITHOUT ROWID;

CREATE INDEX entries_rank ON entries (prestige DESC, level DESC, reached_at ASC, character ASC) WHERE deleted_at IS NULL;
CREATE UNIQUE INDEX entries_name ON entries (lower(name), lower(world)) WHERE deleted_at IS NULL AND name IS NOT NULL;
CREATE UNIQUE INDEX entries_alias ON entries (lower(alias)) WHERE deleted_at IS NULL AND alias IS NOT NULL;
CREATE INDEX entries_deleted ON entries (deleted_at) WHERE deleted_at IS NOT NULL;

-- kind: 'key' (an install's key id), 'character' (an entry id), 'name' (lower case "name@world" or alias),
-- 'word' (lower case, refused anywhere inside an alias).
CREATE TABLE blocked (
  kind TEXT NOT NULL,
  value TEXT NOT NULL,
  PRIMARY KEY (kind, value)
) WITHOUT ROWID;
