-- Who has the plugin running: one row per plugin session, under a random id that is made new each time the plugin
-- loads and is tied to no character, key or name.
CREATE TABLE presence (
  id TEXT PRIMARY KEY,
  seen INTEGER NOT NULL
);
CREATE INDEX presence_seen ON presence (seen);
