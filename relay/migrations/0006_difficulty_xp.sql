-- Each difficulty has its own boards, since it changes how fast XP comes in. xp is the XP inside the current level,
-- so a season counts what is earned as it is earned and not only whole levels.
ALTER TABLE entries ADD COLUMN difficulty TEXT NOT NULL DEFAULT 'normal';
ALTER TABLE entries ADD COLUMN xp INTEGER NOT NULL DEFAULT 0;

DROP INDEX entries_rank;
DROP INDEX entries_season;
CREATE INDEX entries_rank ON entries (difficulty, prestige DESC, level DESC, reached_at ASC, character ASC) WHERE deleted_at IS NULL;
CREATE INDEX entries_season ON entries (difficulty, season, season_xp DESC, season_at ASC, character ASC) WHERE deleted_at IS NULL;
