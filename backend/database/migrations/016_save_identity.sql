-- Identifies a save across session rotation, independently of the bearer token.
ALTER TABLE player_progress ADD COLUMN save_id CHAR(36) NOT NULL DEFAULT (UUID());
